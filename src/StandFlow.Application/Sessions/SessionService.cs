using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Policies;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;
using StandFlow.Domain.Timer;

using SettingsCopier = StandFlow.Application.Settings.SettingsService;

namespace StandFlow.Application.Sessions;

/// <summary>
/// Orquestador de la sesión: serializa los comandos sobre el <see cref="TimerEngine"/>, persiste sus efectos,
/// guarda el checkpoint, recalcula los totales del día, muestra las notificaciones y programa el único timer.
/// </summary>
/// <remarks>
/// <para>Todos los comandos y el callback del timer pasan por un <see cref="SemaphoreSlim"/>(1): nunca corren dos
/// a la vez (Review Focus 4). <see cref="Changed"/> se dispara después de liberar el semáforo y fuera del hilo
/// de UI; <see cref="Current"/> es una instantánea inmutable que se reemplaza de forma atómica. Los toasts y
/// sonidos se encolan durante el comando y se entregan, en orden, después de liberar el semáforo.</para>
/// <para>El servicio se suscribe a <see cref="INotificationService.Activated"/> y despacha las acciones de los
/// toasts con <see cref="HandleActivationAsync"/>; la acción <see cref="NotificationAction.Open"/> la atiende la UI.</para>
/// </remarks>
public sealed class SessionService : IAsyncDisposable
{
    /// <summary>Intervalo máximo entre checkpoints mientras hay jornada abierta.</summary>
    public static readonly TimeSpan CheckpointInterval = TimeSpan.FromSeconds(60);

    // Evita reprogramar en bucle con vencimientos nulos o negativos.
    private static readonly TimeSpan MinDue = TimeSpan.FromSeconds(1);

    // Tolerancia al comparar el tiempo de pie con el objetivo (igual que StatisticsCalculator).
    private static readonly TimeSpan GoalTolerance = TimeSpan.FromSeconds(0.5);

    private readonly IClock _clock;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IProfileRepository _profiles;
    private readonly IActivityRepository _activity;
    private readonly ISnapshotRepository _snapshots;
    private readonly ITimerScheduler _scheduler;
    private readonly INotificationService _notifications;
    private readonly ISoundPlayer _sound;
    private readonly ILogger<SessionService> _logger;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _publishLock = new();
    private readonly Lock _dispatchLock = new();

    // Toasts y sonidos generados bajo _gate; se entregan en orden tras liberarlo (AfterRelease).
    private readonly ConcurrentQueue<Action> _outbox = new();

    // Estado protegido por _gate.
    private TimerEngine? _engine;
    private UserSettings _settings = new();
    private RoutineDurations _durations = RoutineDurations.Moderate;
    private WorkDay? _openDay;
    private DateOnly? _goalNotifiedDate;
    private RecoveryOutcome? _lastRecovery;
    private IDisposable? _timer;
    private bool _closed;

    // Banderas de fin de jornada: se leen y escriben bajo _publishLock (el setter de EndPromptShown no toma _gate).
    private bool _keepWorkingChosen;
    private bool _endPromptShown;

    private SessionSnapshotView _current = SessionSnapshotView.Empty;

    // Número de la última publicación (bajo _publishLock).
    private long _sequence;

    // Se completa al terminar InitializeAsync (con éxito o con error) o al liberar el servicio: las acciones de
    // toast que llegan antes (activación en arranque en frío) esperan a que el motor exista.
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SessionService(
        IClock clock,
        ISettingsRepository settings,
        IProfileRepository profiles,
        IActivityRepository activity,
        ISnapshotRepository snapshots,
        ITimerScheduler scheduler,
        INotificationService notifications,
        ISoundPlayer sound,
        ILogger<SessionService> logger)
    {
        _clock = clock;
        _settingsRepo = settings;
        _profiles = profiles;
        _activity = activity;
        _snapshots = snapshots;
        _scheduler = scheduler;
        _notifications = notifications;
        _sound = sound;
        _logger = logger;
        _notifications.Activated += OnActivated;
    }

    /// <summary>Se dispara tras cada cambio de estado, fuera del hilo de UI.</summary>
    public event EventHandler? Changed;

    public SessionSnapshotView Current => Volatile.Read(ref _current);

    /// <summary>
    /// Copia de la configuración que aplica la sesión (la cargada al inicializar o la última de
    /// <see cref="ApplySettingsAsync"/>). Tras aplicar una configuración nueva se dispara <see cref="Changed"/>.
    /// </summary>
    public UserSettings Settings => SettingsCopier.Copy(Volatile.Read(ref _settings));

    /// <summary>Duraciones del perfil que aplica la sesión (inmutables; se reemplazan en <see cref="ApplySettingsAsync"/>).</summary>
    public RoutineDurations Durations => Volatile.Read(ref _durations);

    /// <summary>
    /// Con una recuperación que cerró la jornada o el segmento (<see cref="RecoveryOutcome.ClosedAfterCrash"/>,
    /// <see cref="RecoveryOutcome.ClosedDayAfterExit"/>): instante hasta el que se guardó. Null en otro caso.
    /// </summary>
    public DateTimeOffset? LastRecoveryAtUtc { get; private set; }

    /// <summary>Para pruebas: true mientras un comando o checkpoint tiene tomado el semáforo.</summary>
    internal bool IsBusy => _gate.CurrentCount == 0;

    /// <summary>El usuario eligió "Seguir trabajando" en la jornada abierta (desactiva el fin por inactividad).</summary>
    public bool KeepWorkingChosen
    {
        get { lock (_publishLock) return _keepWorkingChosen; }
    }

    /// <summary>Ya se mostró "¿Finalizar jornada?" en la jornada abierta. Lo marca el monitor de jornada.</summary>
    public bool EndPromptShown
    {
        get { lock (_publishLock) return _endPromptShown; }
        set
        {
            lock (_publishLock)
            {
                if (_endPromptShown == value) return;
                _endPromptShown = value;
                PublishLocked(_current);
            }

            RaiseChanged();
        }
    }

    /// <summary>Carga configuración y perfil, restaura la instantánea (§6), aplica sus efectos y programa el timer.</summary>
    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var changed = false;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_engine is not null) throw new InvalidOperationException("La sesión ya está inicializada.");

            _settings = await _settingsRepo.GetAsync(ct).ConfigureAwait(false);
            _durations = await LoadDurationsAsync(_settings.ActiveProfileId, ct).ConfigureAwait(false);

            var stored = await _snapshots.LoadAsync(ct).ConfigureAwait(false);
            var persisted = Parse(stored);

            TimerEngine engine;
            IReadOnlyList<EngineEffect> fx;
            RecoveryOutcome outcome;
            if (stored is null || persisted is null)
            {
                engine = new TimerEngine(_clock, ToEngineSettings(_settings), _durations);
                fx = [];
                outcome = RecoveryOutcome.NothingToRestore;
            }
            else
            {
                _goalNotifiedDate = persisted.GoalNotifiedDate;
                _openDay = persisted.Engine.Day is { } day ? ToWorkDay(day) : null;
                (engine, fx, outcome) = TimerEngine.Restore(persisted.Engine, stored.ExitedCleanly,
                    stored.LastCheckpointUtc, stored.ExitedAtUtc, _clock, ToEngineSettings(_settings), _durations);
                if (outcome == RecoveryOutcome.Resumed)
                {
                    lock (_publishLock)
                    {
                        _keepWorkingChosen = persisted.KeepWorkingChosen;
                        _endPromptShown = persisted.EndPromptShown;
                    }
                }
            }

            _engine = engine;
            _lastRecovery = outcome == RecoveryOutcome.NothingToRestore ? null : outcome;
            // Mismo instante de cierre que decide RecoveryPlanner: la salida voluntaria o el último checkpoint.
            LastRecoveryAtUtc = outcome switch
            {
                RecoveryOutcome.ClosedAfterCrash => stored!.LastCheckpointUtc,
                RecoveryOutcome.ClosedDayAfterExit => stored!.ExitedAtUtc ?? stored.LastCheckpointUtc,
                _ => null,
            };
            _logger.LogInformation("Sesión inicializada: recuperación {Outcome}, estado {State}.", outcome, engine.View.State);
            changed = true;

            try
            {
                await CommitAsync(fx, exiting: false, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // El motor ya está cargado: los checkpoints deben seguir aunque falle esta primera persistencia.
                _logger.LogError(ex, "Error al persistir la restauración de la sesión.");
                TryReschedule();
                throw;
            }
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
            _initialized.TrySetResult();
        }
    }

    public Task StartDayAsync(ActivityType initial) => ExecuteAsync(e => e.StartDay(initial));

    public Task PauseAsync() => ExecuteAsync(e => e.Pause(PauseReason.Manual));

    public Task ResumeAsync() => ExecuteAsync(e => e.Resume());

    public Task ConfirmAsync() => ExecuteAsync(e => e.Confirm());

    public Task SnoozeAsync() => ExecuteAsync(e => e.Snooze(TimeSpan.FromMinutes(_settings.SnoozeMinutes)));

    /// <summary>Extiende el segmento en curso; su toast pendiente queda obsoleto y se retira.</summary>
    public Task ExtendAsync(int minutes) => ExecuteAsync(e =>
    {
        var segmentId = e.View.SegmentId;
        var fx = e.Extend(TimeSpan.FromMinutes(minutes));
        if (fx.Count > 0 && segmentId is { } id) RemoveToast(NotificationComposer.SegmentTag(id));
        return fx;
    });

    public Task SkipAsync() => ExecuteAsync(e => e.Skip());

    public Task SwitchToAsync(ActivityType t) => ExecuteAsync(e => e.SwitchTo(t));

    public Task ResetAsync() => ExecuteAsync(e => e.Reset());

    public Task EndDayAsync() => ExecuteAsync(e => e.EndDay());

    /// <summary>"Seguir trabajando": desactiva el fin por inactividad de esta jornada (la medianoche aplica igual).</summary>
    public async Task KeepWorkingAsync()
    {
        var changed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var engine = RequireEngine();
            if (_closed || engine.View.State == TimerState.Idle) return;

            lock (_publishLock)
            {
                _keepWorkingChosen = true;
                PublishLocked(_current);
            }

            changed = true;
            RemoveToast(NotificationComposer.EndPromptTag);
            await SaveSnapshotAsync(engine.ToSnapshot(), exiting: false, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
        }
    }

    /// <summary>Pausa automática (inactividad, bloqueo, suspensión); con Idle, <paramref name="since"/> es el último input.</summary>
    public Task AutoPauseAsync(PauseReason r, DateTimeOffset? since = null) => ExecuteAsync(e => e.Pause(r, since));

    public Task AutoResumeAsync(PauseReason r) => ExecuteAsync(e => e.Resume(r));

    /// <summary>
    /// Fin automático de jornada en <paramref name="atUtc"/>. Si el motor está en una pausa por suspensión se
    /// ignora: al reanudar, el motor termina la jornada en el instante de la suspensión si cambió la fecha
    /// (Review Focus 1), en vez de cortarla a las 23:59:59. Esa reanudación llega con el evento del sistema o, si
    /// Windows no lo avisó, con el primer checkpoint tras <see cref="TimerEngine.SuspendResumeGrace"/>; por eso
    /// ignorar el fin automático aquí nunca deja la jornada abierta indefinidamente.
    /// </summary>
    public Task AutoEndAsync(DateTimeOffset atUtc) => ExecuteAsync(e =>
        e.View is { State: TimerState.Paused, PauseReason: PauseReason.Suspend } ? [] : e.AutoEnd(atUtc));

    public Task ClockChangedAsync() => ExecuteAsync(e =>
    {
        _logger.LogInformation("Cambio del reloj del sistema: se re-ancla la referencia pared↔monotónico.");
        return e.NotifyClockChanged();
    });

    /// <summary>
    /// Checkpoint inmediato (Tick + instantánea), p. ej. ante una excepción no controlada (§10).
    /// Igual que el del timer: un error se registra y no se propaga.
    /// </summary>
    public Task CheckpointAsync() => OnTimerAsync();

    /// <summary>"Salir" (§6): pausa AppClosed, guarda la instantánea como salida voluntaria y detiene el timer.</summary>
    public async Task ExitAsync()
    {
        var changed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_engine is null || _closed) return;
            changed = true;
            // AppExit puede no devolver efectos (p. ej. en pausa Manual); la instantánea se guarda igual.
            await CommitAsync(_engine.AppExit(), exiting: true, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
        }
    }

    /// <summary>
    /// Acción de un toast. Confirmar, posponer y +5 min solo actúan si el toast es del segmento en curso:
    /// un botón de un toast viejo se ignora (Review Focus 3). Si la sesión está en una pausa automática por
    /// inactividad o bloqueo, la acción la reanuda antes de aplicarse (ver <see cref="ApplyToastAction"/>).
    /// </summary>
    public Task HandleActivationAsync(NotificationActivation a) => a.Action switch
    {
        NotificationAction.Confirm => ExecuteAsync(e =>
            IsCurrent(e, a) ? ApplyToastAction(e, a, x => x.Confirm()) : Stale(a)),
        NotificationAction.Snooze => ExecuteAsync(e =>
            IsCurrent(e, a)
                ? ApplyToastAction(e, a, x => x.Snooze(TimeSpan.FromMinutes(_settings.SnoozeMinutes)))
                : Stale(a)),
        NotificationAction.Extend5 => ExecuteAsync(e =>
            IsCurrent(e, a) ? ApplyToastAction(e, a, x => x.Extend(TimeSpan.FromMinutes(5))) : Stale(a)),
        NotificationAction.StartDay => StartDayAsync(ActivityType.Sitting),
        NotificationAction.EndDay => EndDayAsync(),
        NotificationAction.KeepWorking => KeepWorkingAsync(),
        _ => Task.CompletedTask,
    };

    /// <summary>Aplica configuración y duraciones nuevas: el segmento en curso conserva su planificado (Review Focus 2).</summary>
    public async Task ApplySettingsAsync(UserSettings s, RoutineDurations d)
    {
        var changed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _settings = s;
            _durations = d;
            if (_engine is not { } engine || _closed) return;

            changed = true;
            engine.UpdateSettings(ToEngineSettings(s));
            engine.UpdateDurations(d);
            await RecomputeAndSaveIfGoalAsync(engine).ConfigureAwait(false);
            Reschedule();
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
        }
    }

    /// <summary>Recalcula los totales del día (tras editar o borrar historial).</summary>
    public async Task RefreshTodayAsync()
    {
        var changed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var engine = RequireEngine();
            changed = true;
            await RecomputeAndSaveIfGoalAsync(engine).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _notifications.Activated -= OnActivated;
        _initialized.TrySetResult();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _closed = true;
            CancelTimer();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Ejecuta un comando del motor bajo el semáforo. Si falla la persistencia se registra, se reprograma y se
    /// relanza; <see cref="Changed"/> se dispara igual porque el motor ya cambió.
    /// </summary>
    private async Task ExecuteAsync(Func<TimerEngine, IReadOnlyList<EngineEffect>> command,
        [CallerMemberName] string name = "")
    {
        var changed = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var engine = RequireEngine();
            if (_closed)
            {
                _logger.LogDebug("Comando {Command} ignorado: la sesión está cerrada.", name);
                return;
            }

            var fx = command(engine);
            // Lista vacía = comando inválido para el estado actual: no hay nada que persistir.
            if (fx.Count == 0) return;
            changed = true;
            await CommitAsync(fx, exiting: false, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al ejecutar el comando {Command}.", name);
            TryReschedule();
            throw;
        }
        finally
        {
            _gate.Release();
            AfterRelease(changed);
        }
    }

    /// <summary>Callback del timer: Tick + checkpoint. Un error se registra y el ciclo sigue.</summary>
    private async Task OnTimerAsync()
    {
        var ran = false;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_closed || _engine is null) return;
            ran = true;
            var wasSuspended = _engine.View is { State: TimerState.Paused, PauseReason: PauseReason.Suspend };
            var fx = _engine.Tick();
            if (wasSuspended && _engine.View is not { State: TimerState.Paused, PauseReason: PauseReason.Suspend })
            {
                // El timer corre, así que el equipo está despierto: Windows no avisó el despertar.
                _logger.LogWarning("Pausa por suspensión resuelta por el checkpoint: no llegó el evento de reanudación.");
            }

            await CommitAsync(fx, exiting: false, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en el checkpoint del temporizador.");
            TryReschedule();
        }
        finally
        {
            _gate.Release();
            AfterRelease(ran);
        }
    }

    /// <summary>Recalcula el día y, si se marcó el aviso de objetivo, guarda la fecha en la instantánea.</summary>
    private async Task RecomputeAndSaveIfGoalAsync(TimerEngine engine)
    {
        var snap = engine.ToSnapshot();
        if (await RecomputeAsync(engine, snap, CancellationToken.None).ConfigureAwait(false))
            await SaveSnapshotAsync(snap, exiting: false, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>
    /// Entrega, fuera del semáforo y en orden, los toasts y sonidos encolados por el comando; luego
    /// dispara <see cref="Changed"/> si corresponde.
    /// </summary>
    private void AfterRelease(bool changed)
    {
        lock (_dispatchLock)
        {
            while (_outbox.TryDequeue(out var action))
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error al entregar una notificación o sonido.");
                }
            }
        }

        if (changed) RaiseChanged();
    }

    private void RemoveToast(string tag) => _outbox.Enqueue(() => _notifications.Remove(tag));

    /// <summary>
    /// Persiste los efectos en orden, refresca la fila del segmento en curso, recalcula el día, guarda la
    /// instantánea y reprograma (o detiene el timer al salir).
    /// </summary>
    private async Task CommitAsync(IReadOnlyList<EngineEffect> fx, bool exiting, CancellationToken ct)
    {
        var engine = _engine!;
        var view = engine.View;
        ActivitySegment? lastClosed = null;

        foreach (var effect in fx)
        {
            switch (effect)
            {
                case DayStarted d:
                    // La jornada va antes que cualquier segmento (FK).
                    await _activity.AddWorkDayAsync(d.Day, ct).ConfigureAwait(false);
                    _openDay = d.Day;
                    ResetDayFlags();
                    // Un "¿Comenzar jornada?" pendiente ya no aplica: no debe poder abrir otra jornada después.
                    RemoveToast(NotificationComposer.StartPromptTag);
                    break;

                case SegmentStarted s:
                    await _activity.UpsertSegmentAsync(s.Segment, ct).ConfigureAwait(false);
                    break;

                case SegmentClosed c:
                    // Lleva la lista definitiva de pausas: el upsert reemplaza las guardadas.
                    await _activity.UpsertSegmentAsync(c.Segment, ct).ConfigureAwait(false);
                    RemoveToast(NotificationComposer.SegmentTag(c.Segment.Id));
                    lastClosed = c.Segment;
                    break;

                case SegmentDiscarded x:
                    await _activity.DeleteSegmentAsync(x.SegmentId, ct).ConfigureAwait(false);
                    RemoveToast(NotificationComposer.SegmentTag(x.SegmentId));
                    break;

                case DayEnded e:
                    if (_openDay is { } day && day.Id == e.WorkDayId)
                    {
                        day.EndedUtc = e.EndUtc;
                        await _activity.UpdateWorkDayAsync(day, ct).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogWarning("Fin de jornada {WorkDayId} sin jornada abierta conocida.", e.WorkDayId);
                    }

                    _openDay = null;
                    RemoveToast(NotificationComposer.EndPromptTag);
                    ResetDayFlags();
                    _logger.LogInformation("Jornada {WorkDayId} cerrada ({Reason}).", e.WorkDayId, e.Reason);
                    break;

                case NotificationDue n:
                    Notify(n, view, lastClosed);
                    break;

                // PauseClosed: la fila del segmento en curso se refresca abajo con todas sus pausas cerradas.
            }
        }

        var snap = engine.ToSnapshot();
        if (snap is { Segment: { } seg, Day: { } openDay })
        {
            await _activity.UpsertSegmentAsync(InProgressEntity(seg, openDay.Id), ct).ConfigureAwait(false);
            _openDay ??= ToWorkDay(openDay);
        }

        await RecomputeAsync(engine, snap, ct).ConfigureAwait(false);
        await SaveSnapshotAsync(snap, exiting, ct).ConfigureAwait(false);

        if (exiting)
        {
            _closed = true;
            CancelTimer();
        }
        else
        {
            Reschedule();
        }
    }

    private void Notify(NotificationDue n, EngineView view, ActivitySegment? lastClosed)
    {
        if (IsSuppressed(view.State)) return;

        // En modo Auto el aviso lleva el id del segmento nuevo: lo transcurrido es lo del segmento recién cerrado.
        var elapsed = lastClosed is { } c && c.Type == n.Current && c.Id != n.SegmentId
            ? TimeSpan.FromSeconds(c.ActualSeconds)
            : view.SegmentId == n.SegmentId ? view.Active : TimeSpan.Zero;

        if (NotificationComposer.Compose(n, _settings, _durations, elapsed) is { } request) Show(request);
    }

    /// <summary>Encola el toast y su sonido (con la configuración vigente) para entregarlos tras liberar el semáforo.</summary>
    private void Show(NotificationRequest request)
    {
        _outbox.Enqueue(() => _notifications.Show(request));
        if (_settings.SoundEnabled)
        {
            var volume = _settings.SoundVolume;
            _outbox.Enqueue(() => _sound.Play(request.Sound, volume));
        }
    }

    /// <summary>No se notifica en pausa ni fuera del horario o en día no laboral (salvo la opción).</summary>
    private bool IsSuppressed(TimerState state) => state == TimerState.Paused || IsOutsideHoursSuppressed();

    private bool IsOutsideHoursSuppressed()
    {
        if (_settings.NotifyOutsideWorkHours) return false;

        var local = TimeZoneInfo.ConvertTime(_clock.UtcNow, _clock.LocalZone);
        var date = DateOnly.FromDateTime(local.DateTime);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var schedule = new WorkSchedule(_settings.WorkDays, _settings.WorkStart, _settings.WorkEnd);
        return !schedule.IsWorkDay(date) || time < schedule.Start || time >= schedule.End;
    }

    /// <summary>
    /// Totales del día local (segmentos guardados + el en curso desde el motor) y aviso de objetivo diario
    /// la primera vez que se cruza en la fecha.
    /// </summary>
    /// <returns>True si se marcó el aviso de objetivo (la fecha debe guardarse en la instantánea).</returns>
    private async Task<bool> RecomputeAsync(TimerEngine engine, EngineSnapshot snap, CancellationToken ct)
    {
        // Vista del motor, marca monotónica y "ahora" se toman juntos: la UI extrapola desde la marca.
        var view = engine.View;
        var computedAt = _clock.MonotonicTimestamp;
        var now = _clock.UtcNow;
        var zone = _clock.LocalZone;
        var today = RecoveryPlanner.LocalDate(now, zone);

        var rows = await _activity.GetSegmentsOverlappingAsync(
            LocalMidnightUtc(today, zone), LocalMidnightUtc(today.AddDays(1), zone), ct).ConfigureAwait(false);

        var currentId = snap.Segment?.Id;
        var records = rows
            .Where(r => r.Id != currentId && r.EndUtc is not null)
            .Select(ToRecord)
            .ToList();
        if (snap.Segment is { } seg) records.Add(InProgressRecord(seg, now));
        records.Sort((a, b) => a.StartUtc.CompareTo(b.StartUtc));

        var goal = TimeSpan.FromMinutes(_settings.DailyStandingGoalMinutes);
        var stats = StatisticsCalculator.Compute(records, today, today, zone, goal);
        var day = stats.Days[0];

        var goalMarked = false;
        if (goal > TimeSpan.Zero && day.Standing >= goal - GoalTolerance && _goalNotifiedDate != today)
        {
            // Se marca aunque se suprima fuera de horario: no se avisa tarde de un cruce ya ocurrido.
            _goalNotifiedDate = today;
            goalMarked = true;
            if (!IsOutsideHoursSuppressed()) Show(NotificationComposer.Goal(_settings.DailyStandingGoalMinutes));
        }

        lock (_publishLock)
        {
            PublishLocked(new SessionSnapshotView(view, day.Sitting, day.Standing, day.Movement, goal,
                records, false, _lastRecovery, computedAt,
                MovementGoal: TimeSpan.FromMinutes(_settings.DailyMovementGoalMinutes)));
        }

        return goalMarked;
    }

    /// <summary>Publica la vista con la bandera de fin de jornada vigente. Requiere <c>_publishLock</c>.</summary>
    private void PublishLocked(SessionSnapshotView view)
    {
        var active = _endPromptShown && !_keepWorkingChosen && view.Engine.State != TimerState.Idle;
        Volatile.Write(ref _current, view with { EndPromptActive = active, Sequence = ++_sequence });
    }

    private void ResetDayFlags()
    {
        lock (_publishLock)
        {
            _keepWorkingChosen = false;
            _endPromptShown = false;
        }
    }

    private async Task SaveSnapshotAsync(EngineSnapshot snap, bool exiting, CancellationToken ct)
    {
        bool keepWorking, endPrompt;
        lock (_publishLock)
        {
            keepWorking = _keepWorkingChosen;
            endPrompt = _endPromptShown;
        }

        var now = _clock.UtcNow;
        await _snapshots.SaveAsync(new TimerSnapshot
        {
            EngineJson = new PersistedSession(snap, _goalNotifiedDate, keepWorking, endPrompt).ToJson(),
            LastCheckpointUtc = now,
            ExitedCleanly = exiting,
            ExitedAtUtc = exiting ? now : null,
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Programa el próximo Tick: <c>min(vencimiento del motor, ahora + 60 s, cruce del objetivo de pie)</c>.
    /// Sin jornada abierta no hay timer.
    /// </summary>
    private void Reschedule()
    {
        CancelTimer();
        if (_closed || _engine is not { } engine) return;

        var view = engine.View;
        if (view.State == TimerState.Idle) return;

        var now = _clock.UtcNow;
        var due = CheckpointInterval;
        if (engine.NextDeadlineUtc() is { } deadline && deadline - now < due) due = deadline - now;

        var current = Current;
        var counting = view.State is TimerState.Running or TimerState.AwaitingConfirmation;
        if (counting && view.Current == ActivityType.Standing && current.StandingGoal > TimeSpan.Zero
            && _goalNotifiedDate != RecoveryPlanner.LocalDate(now, _clock.LocalZone))
        {
            var toGoal = current.StandingGoal - current.TodayStanding;
            if (toGoal > TimeSpan.Zero && toGoal < due) due = toGoal;
        }

        if (due < MinDue) due = MinDue;
        _timer = _scheduler.Schedule(due, OnTimerAsync);
    }

    private void TryReschedule()
    {
        try
        {
            Reschedule();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo reprogramar el temporizador.");
        }
    }

    private void CancelTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    private void RaiseChanged()
    {
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error en un suscriptor de SessionService.Changed.");
        }
    }

    private async void OnActivated(object? sender, NotificationActivation a)
    {
        try
        {
            await _initialized.Task.ConfigureAwait(false);
            await HandleActivationAsync(a).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al atender la acción {Action} de una notificación.", a.Action);
        }
    }

    private static bool IsCurrent(TimerEngine e, NotificationActivation a) =>
        a.SegmentId is { } id && e.View.SegmentId == id;

    /// <summary>
    /// Aplica el botón de un toast del segmento en curso. Pulsarlo prueba que el usuario está presente: si la sesión
    /// está en una pausa automática por inactividad o bloqueo, se reanuda primero (el motor solo acepta estas
    /// acciones contando y, sin esto, las descartaba en silencio). Una pausa manual (decisión explícita), de
    /// suspensión o de cierre de la app no se toca y la acción se ignora con una línea de registro.
    /// </summary>
    private IReadOnlyList<EngineEffect> ApplyToastAction(
        TimerEngine e, NotificationActivation a, Func<TimerEngine, IReadOnlyList<EngineEffect>> action)
    {
        var fx = new List<EngineEffect>();
        if (e.View is { State: TimerState.Paused, PauseReason: { } reason } && reason is PauseReason.Idle or PauseReason.Lock)
        {
            _logger.LogInformation("Acción {Action} de un toast: se reanuda la pausa {Reason} (el usuario está presente).",
                a.Action, reason);
            fx.AddRange(e.Resume(reason));
        }

        fx.AddRange(action(e));
        if (fx.Count == 0)
        {
            _logger.LogInformation("Acción {Action} de un toast ignorada: la sesión está en {State}.",
                a.Action, e.View.State);
        }

        return fx;
    }

    private IReadOnlyList<EngineEffect> Stale(NotificationActivation a)
    {
        _logger.LogInformation("Acción {Action} de un toast del segmento {SegmentId} ignorada: ya no está en curso.",
            a.Action, a.SegmentId);
        return [];
    }

    private TimerEngine RequireEngine() =>
        _engine ?? throw new InvalidOperationException("La sesión no está inicializada (falta InitializeAsync).");

    private async Task<RoutineDurations> LoadDurationsAsync(Guid profileId, CancellationToken ct)
    {
        if (await _profiles.GetAsync(profileId, ct).ConfigureAwait(false) is { } profile) return profile.ToDurations();

        _logger.LogWarning("Perfil activo {ProfileId} no encontrado: se usa Moderado 60/30/5.", profileId);
        return RoutineDurations.Moderate;
    }

    private PersistedSession? Parse(TimerSnapshot? stored)
    {
        if (stored is null || string.IsNullOrWhiteSpace(stored.EngineJson)) return null;
        try
        {
            return PersistedSession.FromJson(stored.EngineJson);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException)
        {
            _logger.LogError(ex, "Instantánea del temporizador ilegible: se inicia sin restaurar.");
            return null;
        }
    }

    private static EngineSettings ToEngineSettings(UserSettings s) => new(
        s.TransitionMode, TimeSpan.FromMinutes(s.EarlyReminderMinutes), s.PauseOnLock, s.IdleAutoPause);

    private static WorkDay ToWorkDay(WorkDaySnapshot d) => new()
    {
        Id = d.Id,
        LocalDate = d.LocalDate,
        StartedUtc = d.StartedUtc,
        ProfileSnapshot = d.ProfileSnapshot,
    };

    /// <summary>Fila del segmento en curso: sin fin, con lo activo hasta ahora y sus pausas cerradas.</summary>
    private static ActivitySegment InProgressEntity(SegmentSnapshot s, Guid workDayId) => new()
    {
        Id = s.Id,
        WorkDayId = workDayId,
        Type = s.Type,
        StartUtc = s.StartUtc,
        EndUtc = null,
        PlannedSeconds = Seconds(s.Planned),
        ActualSeconds = Seconds(s.Active),
        PausedSeconds = Seconds(s.Pauses.Aggregate(TimeSpan.Zero, (sum, p) => sum + (p.EndUtc - p.StartUtc))),
        Status = SegmentStatus.InProgress,
        Pauses = s.Pauses.Select(p => new PauseInterval
        {
            Id = p.Id,
            SegmentId = s.Id,
            StartUtc = p.StartUtc,
            EndUtc = p.EndUtc,
            Reason = p.Reason,
        }).ToList(),
    };

    /// <summary>
    /// Segmento en curso sobre su línea de tiempo derivada: fin = inicio + activo + pausado, con la pausa
    /// abierta truncada en ahora.
    /// </summary>
    private static SegmentRecord InProgressRecord(SegmentSnapshot s, DateTimeOffset now)
    {
        var pauses = s.Pauses.Select(p => new PauseSpan(p.StartUtc, p.EndUtc, p.Reason)).ToList();
        var paused = s.Pauses.Aggregate(TimeSpan.Zero, (sum, p) => sum + (p.EndUtc - p.StartUtc));
        if (s.OpenPause is { } open)
        {
            var elapsed = now - open.WallStartUtc;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            pauses.Add(new PauseSpan(open.DerivedStartUtc, open.DerivedStartUtc + elapsed, open.Reason));
            paused += elapsed;
        }

        return new SegmentRecord(s.Id, s.Type, s.StartUtc, s.StartUtc + s.Active + paused, Seconds(s.Planned),
            Seconds(s.Active), Seconds(paused), SegmentStatus.InProgress, null, false, pauses);
    }

    private static SegmentRecord ToRecord(ActivitySegment a) => new(
        a.Id, a.Type, a.StartUtc, a.EndUtc!.Value, a.PlannedSeconds, a.ActualSeconds, a.PausedSeconds, a.Status,
        a.EndReason, a.IsManuallyEdited,
        a.Pauses.Where(p => p.EndUtc is not null).Select(p => new PauseSpan(p.StartUtc, p.EndUtc!.Value, p.Reason)).ToList());

    private static int Seconds(TimeSpan t) => (int)(t.Ticks / TimeSpan.TicksPerSecond);

    private static DateTimeOffset LocalMidnightUtc(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
