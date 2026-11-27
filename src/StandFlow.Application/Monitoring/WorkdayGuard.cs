using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Policies;
using StandFlow.Domain.Time;

namespace StandFlow.Application.Monitoring;

/// <summary>
/// Horario laboral y fin automático de jornada (§6, §9): evalúa <see cref="WorkdayPolicy"/> en el próximo instante
/// relevante (<see cref="WorkdayPolicy.NextCheckUtc"/>, sin polling salvo la espera de inactividad tras el fin
/// del horario) y tras cada <see cref="SessionService.Changed"/> que altere jornada, banderas de fin o horario.
/// </summary>
/// <remarks>
/// <para>"¿Comenzar jornada?": un toast por fecha local, recordado en memoria. Si la app se reinicia dentro del
/// horario sin haber abierto jornada, se vuelve a preguntar una vez (es el caso "la app arranca dentro del
/// horario" de §9). "¿Finalizar jornada?": toast y <see cref="SessionService.EndPromptShown"/> (persistido en la
/// instantánea con la jornada). Fin automático: <see cref="SessionService.AutoEndAsync"/>. Las respuestas a los
/// toasts llegan por <see cref="SessionService.HandleActivationAsync"/>.</para>
/// <para>Ante un cambio de hora/zona o una reanudación tras suspensión se reevalúa de inmediato (el timer pendiente
/// se calculó con la hora anterior). Los errores se registran, no se lanzan.</para>
/// </remarks>
public sealed class WorkdayGuard : IDisposable
{
    // La política puede devolver un límite igual a "ahora": nunca se reprograma por debajo de esto.
    private static readonly TimeSpan MinDue = TimeSpan.FromSeconds(1);

    // Si una evaluación falla, se reintenta tras este intervalo.
    private static readonly TimeSpan RetryDue = TimeSpan.FromMinutes(1);

    private readonly SessionService _session;
    private readonly IClock _clock;
    private readonly IIdleDetector _idle;
    private readonly ITimerScheduler _scheduler;
    private readonly INotificationService _notifications;
    private readonly ISoundPlayer _sound;
    private readonly ISystemEventsSource _events;
    private readonly ITimeZoneRefresher _timeZone;
    private readonly ILogger<WorkdayGuard> _logger;

    // Serializa las evaluaciones (timer, Changed y eventos de sistema pueden coincidir).
    private readonly SemaphoreSlim _checkGate = new(1, 1);

    private readonly Lock _lock = new();
    private IDisposable? _timer;
    private long _generation;
    private RelevantState? _lastEvaluated;
    private bool _started;
    private bool _disposed;

    // Bajo _checkGate (o antes de la primera evaluación).
    private DateOnly? _startPromptShownFor;

    public WorkdayGuard(SessionService session, IClock clock, IIdleDetector idle, ITimerScheduler scheduler,
        INotificationService notifications, ISoundPlayer sound, ISystemEventsSource events,
        ITimeZoneRefresher timeZone, ILogger<WorkdayGuard> logger)
    {
        _session = session;
        _clock = clock;
        _idle = idle;
        _scheduler = scheduler;
        _notifications = notifications;
        _sound = sound;
        _events = events;
        _timeZone = timeZone;
        _logger = logger;
    }

    /// <param name="appJustStarted">
    /// True al arrancar la app: si arranca dentro del horario sin jornada abierta, pregunta "¿Comenzar jornada?".
    /// False (monitor iniciado con la app ya en marcha): si ya pasó la hora de inicio de hoy, no pregunta hasta el
    /// próximo inicio de horario.
    /// </param>
    public void Start(bool appJustStarted)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started) return;
            _started = true;
        }

        if (!appJustStarted)
        {
            var s = _session.Settings;
            var local = TimeZoneInfo.ConvertTime(_clock.UtcNow, _clock.LocalZone);
            var today = DateOnly.FromDateTime(local.DateTime);
            if (Schedule(s).IsWorkDay(today) && TimeOnly.FromDateTime(local.DateTime) >= s.WorkStart)
                _startPromptShownFor = today;
        }

        _session.Changed += OnSessionChanged;
        _events.TimeChanged += OnTimeChanged;
        _events.Resumed += OnResumed;
        ScheduleCheck(TimeSpan.Zero);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _generation++;
            _timer?.Dispose();
            _timer = null;
        }

        _session.Changed -= OnSessionChanged;
        _events.TimeChanged -= OnTimeChanged;
        _events.Resumed -= OnResumed;
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        try
        {
            var state = Relevant(_session.Settings);
            lock (_lock)
            {
                if (_disposed || state == _lastEvaluated) return;
            }

            ScheduleCheck(TimeSpan.Zero);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al atender un cambio de la sesión en el monitor de jornada.");
        }
    }

    private void OnTimeChanged(object? sender, EventArgs e)
    {
        // Idempotente: el puente de eventos también refresca; aquí se asegura antes de reevaluar.
        try
        {
            _timeZone.Refresh();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo refrescar la zona horaria local.");
        }

        ScheduleCheck(TimeSpan.Zero);
    }

    private void OnResumed(object? sender, EventArgs e) => ScheduleCheck(TimeSpan.Zero);

    /// <summary>Reemplaza la evaluación pendiente por una en <paramref name="due"/>.</summary>
    private void ScheduleCheck(TimeSpan due)
    {
        try
        {
            lock (_lock)
            {
                if (_disposed) return;
                _timer?.Dispose();
                var generation = ++_generation;
                _timer = _scheduler.Schedule(due, () => CheckAsync(generation));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo programar la evaluación del horario laboral.");
        }
    }

    private async Task CheckAsync(long generation)
    {
        lock (_lock)
        {
            if (_disposed || generation != _generation) return;
            _timer = null;
        }

        await _checkGate.WaitAsync().ConfigureAwait(false);
        var next = RetryDue;
        try
        {
            // Mientras se esperaba el semáforo pudo programarse otra evaluación (o desecharse el monitor):
            // esta quedó obsoleta y la vigente se encarga.
            lock (_lock)
            {
                if (_disposed || generation != _generation) return;
            }

            var settings = _session.Settings;
            var evaluated = Relevant(settings);
            await EvaluateAsync(settings).ConfigureAwait(false);

            // Siempre con un contexto nuevo: Evaluate antes que NextCheckUtc (la política lo exige).
            var after = _session.Settings;
            var current = Relevant(after);
            lock (_lock) _lastEvaluated = evaluated;
            if (current != evaluated)
            {
                // Cambió durante la evaluación (por lo actuado o por un comando concurrente): reevaluar ya.
                next = TimeSpan.Zero;
            }
            else
            {
                var now = _clock.UtcNow;
                next = WorkdayPolicy.NextCheckUtc(Context(after, now)) - now;
                if (next < MinDue) next = MinDue;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al evaluar el horario laboral.");
        }
        finally
        {
            _checkGate.Release();
        }

        ScheduleCheck(next);
    }

    private async Task EvaluateAsync(UserSettings settings)
    {
        var now = _clock.UtcNow;
        var context = Context(settings, now);
        var decision = WorkdayPolicy.Evaluate(context);

        if (decision.ShowStartPrompt)
        {
            _startPromptShownFor = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, context.Zone).DateTime);
            _logger.LogInformation("Dentro del horario sin jornada abierta: se pregunta si comenzar.");
            Show(NotificationComposer.StartPrompt(settings.WorkStart), settings);
        }

        if (decision.ShowEndPrompt)
        {
            // La bandera va antes que el toast: si el toast falla no se reintenta en bucle.
            _session.EndPromptShown = true;
            _logger.LogInformation("Fin del horario con jornada abierta: se pregunta si finalizar.");
            Show(NotificationComposer.EndPrompt(settings.WorkEnd), settings);
        }

        if (decision.AutoEndAtUtc is { } at)
        {
            _logger.LogInformation("Fin automático de la jornada en {At}.", at);
            await _session.AutoEndAsync(at).ConfigureAwait(false);
        }
    }

    private WorkdayContext Context(UserSettings s, DateTimeOffset now)
    {
        var view = _session.Current.Engine;
        var openDay = view.State == TimerState.Idle ? null : view.WorkDayDate;
        return new WorkdayContext(
            now,
            _clock.LocalZone,
            Schedule(s),
            TimeSpan.FromMinutes(s.IdleThresholdMinutes),
            openDay,
            openDay is null ? null : _idle.GetLastInputUtc(),
            _session.KeepWorkingChosen,
            _session.EndPromptShown,
            _startPromptShownFor);
    }

    private void Show(NotificationRequest request, UserSettings settings)
    {
        try
        {
            _notifications.Show(request);
            if (settings.SoundEnabled) _sound.Play(request.Sound, settings.SoundVolume);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al mostrar el aviso {Tag}.", request.Tag);
        }
    }

    private RelevantState Relevant(UserSettings s)
    {
        var view = _session.Current.Engine;
        var openDay = view.State == TimerState.Idle ? null : view.WorkDayDate;
        // En pausa por suspensión la sesión ignora el fin automático: al salir de ella hay que reevaluar.
        var suspended = view is { State: TimerState.Paused, PauseReason: PauseReason.Suspend };
        return new RelevantState(openDay, suspended, _session.KeepWorkingChosen, _session.EndPromptShown,
            s.WorkDays, s.WorkStart, s.WorkEnd, s.IdleThresholdMinutes);
    }

    private static WorkSchedule Schedule(UserSettings s) => new(s.WorkDays, s.WorkStart, s.WorkEnd);

    /// <summary>Lo que cambia las decisiones de la política (los checkpoints de la sesión no).</summary>
    private readonly record struct RelevantState(
        DateOnly? OpenDay,
        bool PausedBySuspend,
        bool KeepWorkingChosen,
        bool EndPromptShown,
        DayOfWeekFlags WorkDays,
        TimeOnly WorkStart,
        TimeOnly WorkEnd,
        int IdleThresholdMinutes);
}
