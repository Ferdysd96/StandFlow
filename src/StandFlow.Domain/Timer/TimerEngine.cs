using System.Text.Json;

using StandFlow.Domain.Entities;
using StandFlow.Domain.Time;

namespace StandFlow.Domain.Timer;

/// <summary>
/// Máquina de estados pura del temporizador (§6). Mide el tiempo activo con el reloj monotónico,
/// deriva los instantes de pared de cada segmento y devuelve efectos en vez de persistir o notificar.
/// Los comandos inválidos para el estado actual devuelven una lista vacía.
/// </summary>
/// <remarks>
/// <para>Pausas: hay como máximo una pausa abierta. Toda pausa que se cierra (al reanudar, al cerrar el
/// segmento estando en pausa o al detectar una suspensión sin evento) emite <see cref="PauseClosed"/> y
/// queda además en <c>Pauses</c> del segmento, de modo que <see cref="SegmentClosed"/> la incluye.</para>
/// <para>Línea de tiempo derivada: el inicio de cada pausa se ubica en <c>StartUtc + Activo + Pausado</c>
/// del segmento y su fin en inicio + duración; así las pausas encajan dentro de
/// <c>[StartUtc, EndUtc]</c> aunque el reloj de pared haya saltado.</para>
/// </remarks>
public sealed class TimerEngine
{
    /// <summary>Margen sobre el próximo vencimiento a partir del cual un Tick tardío se considera suspensión.</summary>
    public static readonly TimeSpan MonotonicSleepTolerance = TimeSpan.FromSeconds(120);

    /// <summary>Exceso de la pared sobre el monotónico a partir del cual se registra una suspensión.</summary>
    public static readonly TimeSpan WallGapTolerance = TimeSpan.FromSeconds(60);

    private readonly IClock _clock;
    private EngineSettings _settings;
    private RoutineDurations _durations;

    private TimerState _state = TimerState.Idle;
    private WorkDay? _day;
    private SegmentState? _segment;

    // Último instante observado (fin de cualquier comando válido o Tick) y el Tick que se esperaba después.
    private DateTimeOffset _observedWall;
    private long _observedMono;
    private MonoDeadline? _expectedTick;

    public TimerEngine(IClock clock, EngineSettings settings, RoutineDurations durations)
    {
        _clock = clock;
        _settings = settings;
        _durations = durations;
    }

    public EngineView View
    {
        get
        {
            if (_state == TimerState.Idle || _segment is null || _day is null) return EngineView.Idle;

            var active = Active;
            var planned = _segment.Planned;
            return new EngineView(
                _state,
                _segment.Type,
                NextType,
                _segment.OpenPause?.Reason,
                active,
                planned,
                Remaining: active < planned ? planned - active : TimeSpan.Zero,
                Overtime: active > planned ? active - planned : TimeSpan.Zero,
                _day.Id,
                _segment.Id,
                _segment.StartUtc,
                _day.LocalDate,
                StateBeforePause: _state == TimerState.Paused ? _segment.Type : null);
        }
    }

    public IReadOnlyList<EngineEffect> StartDay(ActivityType initial)
    {
        if (_state != TimerState.Idle) return [];

        var before = _state;
        var startUtc = _clock.UtcNow;
        _day = new WorkDay
        {
            Id = Guid.NewGuid(),
            StartedUtc = startUtc,
            LocalDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startUtc, _clock.LocalZone).DateTime),
            ProfileSnapshot = JsonSerializer.Serialize(_durations),
        };

        var fx = new List<EngineEffect> { new DayStarted(Copy(_day)) };
        OpenSegment(initial, startUtc, TimeSpan.Zero, fx);
        _state = TimerState.Running;
        return Done(fx, before);
    }

    public IReadOnlyList<EngineEffect> Confirm()
    {
        if (_state != TimerState.AwaitingConfirmation) return [];

        var before = _state;
        var fx = BeginCommand();
        CloseAndOpen(EndReason.PlannedTransition, NextType, fx);
        return Done(fx, before);
    }

    public IReadOnlyList<EngineEffect> Snooze(TimeSpan duration)
    {
        if (_state != TimerState.AwaitingConfirmation || _segment is null || duration <= TimeSpan.Zero) return [];

        var fx = BeginCommand();
        // Anclado al monotónico: un salto del reloj de pared no adelanta ni atrasa el recordatorio.
        _segment.Snooze = new MonoDeadline(_clock.MonotonicTimestamp, duration);
        return Done(fx, _state, forceStateChanged: true);
    }

    public IReadOnlyList<EngineEffect> Extend(TimeSpan amount)
    {
        if (_segment is null || amount <= TimeSpan.Zero || !IsCounting) return [];

        var before = _state;
        var fx = BeginCommand();
        switch (_state)
        {
            case TimerState.Running:
                _segment.Planned += amount;
                break;
            case TimerState.AwaitingConfirmation:
                // N minutos desde ahora: el sobretiempo ya transcurrido queda dentro de lo planificado.
                _segment.Planned = Active + amount;
                _segment.DueNotified = false;
                _segment.Snooze = null;
                _state = TimerState.Running;
                break;
            default:
                return [];
        }

        return Done(fx, before, forceStateChanged: true);
    }

    public IReadOnlyList<EngineEffect> Skip()
    {
        if (_state == TimerState.Idle || _segment is null) return [];

        var before = _state;
        var fx = BeginCommand();
        CloseAndOpen(EndReason.Skip, NextType, fx);
        return Done(fx, before);
    }

    public IReadOnlyList<EngineEffect> SwitchTo(ActivityType type)
    {
        if (_state == TimerState.Idle || _segment is null || _segment.Type == type) return [];

        var before = _state;
        var fx = BeginCommand();
        CloseAndOpen(EndReason.ManualSwitch, type, fx);
        return Done(fx, before);
    }

    public IReadOnlyList<EngineEffect> Reset()
    {
        if (_state is not (TimerState.Running or TimerState.Paused) || _segment is null) return [];

        var before = _state;
        var fx = BeginCommand();
        CloseAndOpen(EndReason.Reset, _segment.Type, fx);
        return Done(fx, before);
    }

    public IReadOnlyList<EngineEffect> EndDay()
    {
        if (_state == TimerState.Idle || _day is null) return [];

        var before = _state;
        var fx = BeginCommand();
        ClosePauseIfOpen(fx);
        var endUtc = CloseSegment(EndReason.DayEnded, Active, fx);
        _day.EndedUtc = endUtc;
        fx.Add(new DayEnded(_day.Id, endUtc, EndReason.DayEnded));

        _day = null;
        _segment = null;
        _state = TimerState.Idle;
        return Done(fx, before);
    }

    /// <summary>
    /// Abre una pausa (solo en Running o AwaitingConfirmation). Idle y Lock se ignoran durante Movement o
    /// si su opción está desactivada. <paramref name="startedAtUtc"/> solo se usa con
    /// <see cref="PauseReason.Idle"/>: la pausa se fecha desde el último input y ese tramo se descuenta
    /// del tiempo activo, acotado al activo acumulado desde la última reanudación: nunca borra trabajo
    /// registrado antes de una pausa previa ni se superpone a ella. Estando ya en pausa solo tiene efecto una pausa
    /// <see cref="PauseReason.Manual"/> sobre una automática: la automática se cierra y se abre una Manual
    /// en ese instante, para que la reanudación automática ya no pueda quitarla.
    /// </summary>
    public IReadOnlyList<EngineEffect> Pause(PauseReason reason, DateTimeOffset? startedAtUtc = null)
    {
        if (_segment is not { } seg) return [];

        var before = _state;
        if (_state == TimerState.Paused)
        {
            if (reason != PauseReason.Manual || seg.OpenPause is not { } open || open.Reason == PauseReason.Manual)
                return [];

            var fx = new List<EngineEffect>();
            ClosePauseIfOpen(fx);
            OpenPause(seg, PauseReason.Manual, open.ResumeTo, TimeSpan.Zero);
            return Done(fx, before);
        }

        if (!IsCounting) return [];
        if (reason is PauseReason.Idle or PauseReason.Lock && seg.Type == ActivityType.Movement) return [];
        if (reason == PauseReason.Idle && !_settings.IdleAutoPause) return [];
        if (reason == PauseReason.Lock && !_settings.PauseOnLock) return [];

        var pauseFx = BeginCommand();
        var active = Active;
        var retro = TimeSpan.Zero;
        if (reason == PauseReason.Idle && startedAtUtc is { } since)
        {
            // Solo el activo acumulado desde la última reanudación (o pausa detectada) puede descontarse.
            var sinceResume = Clamp(_clock.Between(seg.MonoAtResume, _clock.MonotonicTimestamp), TimeSpan.Zero, active);
            retro = Clamp(_clock.UtcNow - since, TimeSpan.Zero, sinceResume);
        }

        seg.ActiveAtResume = active - retro;
        OpenPause(seg, reason, _state, retro);
        _state = TimerState.Paused;
        return Done(pauseFx, before);
    }

    /// <summary>
    /// Reanuda al estado previo a la pausa. <paramref name="clearing"/> null = reanudación manual (quita
    /// cualquier pausa); con valor, solo si la pausa abierta tiene esa razón. Si la pausa venía de
    /// AwaitingConfirmation pero el descuento retroactivo dejó el activo bajo lo planificado, vuelve a
    /// Running (el aviso ya se dio: al cumplirse de nuevo pasa a Awaiting sin re-notificar).
    /// </summary>
    public IReadOnlyList<EngineEffect> Resume(PauseReason? clearing = null)
    {
        if (_state != TimerState.Paused || _segment is not { OpenPause: { } open } seg) return [];
        if (clearing is { } r && open.Reason != r) return [];

        var before = _state;
        var fx = new List<EngineEffect>();
        ClosePauseIfOpen(fx);
        seg.MonoAtResume = _clock.MonotonicTimestamp;

        if (open.ResumeTo == TimerState.AwaitingConfirmation && seg.ActiveAtResume < seg.Planned)
        {
            seg.Snooze = null;
            _state = TimerState.Running;
        }
        else
        {
            _state = open.ResumeTo;
        }

        return Done(fx, before);
    }

    /// <summary>
    /// Cambio del reloj de pared (TimeChanged): re-ancla la referencia pared↔monotónico para que el salto
    /// no se interprete como suspensión en el próximo Tick. Las duraciones ya no dependen de la pared.
    /// </summary>
    public IReadOnlyList<EngineEffect> NotifyClockChanged()
    {
        if (_state == TimerState.Idle) return [];

        _observedWall = _clock.UtcNow - _clock.Between(_observedMono, _clock.MonotonicTimestamp);
        return [StateChanged.Instance];
    }

    public IReadOnlyList<EngineEffect> Tick()
    {
        if (_state == TimerState.Idle) return [];

        var before = _state;
        var fx = new List<EngineEffect>();
        if (IsCounting) DetectUnreportedSleep(fx, applyMonotonicRule: true);

        switch (_state)
        {
            case TimerState.Running:
                EvaluateRunning(fx);
                break;
            case TimerState.AwaitingConfirmation:
                EvaluateSnooze(fx);
                break;
        }

        return Done(fx, before);
    }

    /// <summary>Próximo instante de pared en que <see cref="Tick"/> tiene algo que hacer, o null.</summary>
    public DateTimeOffset? NextDeadlineUtc() => TimeUntilDeadline() is { } wait ? _clock.UtcNow + wait : null;

    /// <summary>Las nuevas duraciones se aplican desde el próximo segmento; el actual conserva su planificado.</summary>
    public void UpdateDurations(RoutineDurations d) => _durations = d;

    public void UpdateSettings(EngineSettings s) => _settings = s;

    private bool IsCounting => _state is TimerState.Running or TimerState.AwaitingConfirmation;

    private ActivityType NextType => ActivityCycle.Next(_segment!.Type, _durations.MovementEnabled);

    /// <summary>Tiempo activo del segmento: acumulado al último reanudar + avance monotónico si cuenta.</summary>
    private TimeSpan Active
    {
        get
        {
            if (_segment is null) return TimeSpan.Zero;
            if (!IsCounting) return _segment.ActiveAtResume;
            return ActiveAt(_clock.MonotonicTimestamp);
        }
    }

    private TimeSpan ActiveAt(long mono)
    {
        var seg = _segment!;
        var delta = _clock.Between(seg.MonoAtResume, mono);
        return seg.ActiveAtResume + (delta > TimeSpan.Zero ? delta : TimeSpan.Zero);
    }

    private TimeSpan? TimeUntilDeadline()
    {
        if (_segment is null) return null;

        switch (_state)
        {
            case TimerState.Running:
            {
                var active = Active;
                var planned = _segment.Planned;
                if (!_segment.EarlyNotified && EarlyReminderApplies(planned))
                {
                    var early = planned - _settings.EarlyReminder;
                    if (active < early) return early - active;
                }

                return active < planned ? planned - active : TimeSpan.Zero;
            }
            case TimerState.AwaitingConfirmation:
                return _segment.Snooze?.Remaining(_clock);
            default:
                return null;
        }
    }

    private bool EarlyReminderApplies(TimeSpan planned) =>
        _settings.EarlyReminder > TimeSpan.Zero && planned > _settings.EarlyReminder;

    /// <summary>
    /// Red de seguridad ante suspensiones sin evento. (a) Si el Tick llega más de
    /// <see cref="MonotonicSleepTolerance"/> después del vencimiento que el motor esperaba, el intervalo
    /// desde la última observación es una pausa <c>Suspend</c> y el activo queda en el valor observado.
    /// (b) Si no, pero la pared avanzó más de <see cref="WallGapTolerance"/> por encima del monotónico, esa
    /// diferencia es una pausa <c>Suspend</c> (el activo no cambia). <see cref="NotifyClockChanged"/>
    /// re-ancla la pared y anula (b) para ese intervalo. Toda pausa detectada es un punto de reanudación
    /// (un descuento retroactivo posterior no puede alcanzar el tramo anterior).
    /// <para>Los comandos aplican solo (b) antes de actuar (<see cref="BeginCommand"/>): (a) es una
    /// inferencia que depende de que el Tick llegue a cada vencimiento, y un comando puede llegar
    /// legítimamente tarde respecto de un vencimiento sin Tick intermedio.</para>
    /// </summary>
    private void DetectUnreportedSleep(List<EngineEffect> fx, bool applyMonotonicRule)
    {
        var seg = _segment!;
        var nowMono = _clock.MonotonicTimestamp;
        var wallGap = _clock.UtcNow - _observedWall;

        if (applyMonotonicRule && _expectedTick is { } expected && -expected.Remaining(_clock) > MonotonicSleepTolerance)
        {
            var activeAtObserved = ActiveAt(_observedMono);
            seg.ActiveAtResume = activeAtObserved;
            seg.MonoAtResume = nowMono;
            AddClosedPause(seg, Guid.NewGuid(), PauseReason.Suspend,
                seg.StartUtc + activeAtObserved + seg.PausedTotal, Clamp(wallGap, TimeSpan.Zero, TimeSpan.MaxValue), fx);
            return;
        }

        var excess = wallGap - _clock.Between(_observedMono, nowMono);
        if (excess <= WallGapTolerance) return;

        var active = Active;
        AddClosedPause(seg, Guid.NewGuid(), PauseReason.Suspend, seg.StartUtc + active + seg.PausedTotal, excess, fx);
        seg.ActiveAtResume = active;
        seg.MonoAtResume = nowMono;
    }

    /// <summary>Inicio de un comando válido: registra una suspensión sin evento (regla b) antes de actuar.</summary>
    private List<EngineEffect> BeginCommand()
    {
        var fx = new List<EngineEffect>();
        if (IsCounting) DetectUnreportedSleep(fx, applyMonotonicRule: false);
        return fx;
    }

    private void EvaluateRunning(List<EngineEffect> fx)
    {
        while (_segment is { } seg)
        {
            var active = Active;
            if (active < seg.Planned)
            {
                if (!seg.EarlyNotified && EarlyReminderApplies(seg.Planned)
                    && active >= seg.Planned - _settings.EarlyReminder)
                {
                    seg.EarlyNotified = true;
                    fx.Add(new NotificationDue(NotificationKind.EarlyReminder, seg.Id, seg.Type, NextType));
                }

                return;
            }

            // Lo planificado se cumplió: el recordatorio anticipado ya no tiene sentido.
            seg.EarlyNotified = true;

            if (_settings.Mode == TransitionMode.ManualConfirm)
            {
                _state = TimerState.AwaitingConfirmation;
                if (!seg.DueNotified)
                {
                    seg.DueNotified = true;
                    fx.Add(new NotificationDue(NotificationKind.TransitionDue, seg.Id, seg.Type, NextType));
                }

                return;
            }

            // Modo Auto: cierre con lo planificado exacto; el excedente pasa al segmento siguiente.
            // El aviso va etiquetado con el segmento nuevo (vivo) para que sus botones no queden obsoletos.
            var closedType = seg.Type;
            var next = NextType;
            var endUtc = CloseSegment(EndReason.AutoTransition, seg.Planned, fx);
            OpenSegment(next, endUtc, active - seg.Planned, fx);
            fx.Add(new NotificationDue(NotificationKind.TransitionDue, _segment.Id, closedType, next));

            if (_segment.Planned <= TimeSpan.Zero) return;
        }
    }

    private void EvaluateSnooze(List<EngineEffect> fx)
    {
        if (_segment is not { Snooze: { } snooze } seg || snooze.Remaining(_clock) > TimeSpan.Zero) return;

        seg.Snooze = null;
        fx.Add(new NotificationDue(NotificationKind.TransitionReminder, seg.Id, seg.Type, NextType));
    }

    private void CloseAndOpen(EndReason reason, ActivityType nextType, List<EngineEffect> fx)
    {
        ClosePauseIfOpen(fx);
        var endUtc = CloseSegment(reason, Active, fx);
        OpenSegment(nextType, endUtc, TimeSpan.Zero, fx);
        _state = TimerState.Running;
    }

    private void OpenPause(SegmentState seg, PauseReason reason, TimerState resumeTo, TimeSpan retro)
    {
        seg.OpenPause = new OpenPauseState(
            Guid.NewGuid(),
            reason,
            DerivedStartUtc: seg.StartUtc + seg.ActiveAtResume + seg.PausedTotal,
            WallStartUtc: _clock.UtcNow - retro,
            resumeTo);
    }

    /// <summary>Cierra la pausa abierta (si la hay): duración = diferencia de pared, acotada a ≥ 0.</summary>
    private void ClosePauseIfOpen(List<EngineEffect> fx)
    {
        if (_segment is not { OpenPause: { } open } seg) return;

        var duration = Clamp(_clock.UtcNow - open.WallStartUtc, TimeSpan.Zero, TimeSpan.MaxValue);
        AddClosedPause(seg, open.Id, open.Reason, open.DerivedStartUtc, duration, fx);
        seg.OpenPause = null;
    }

    private static void AddClosedPause(SegmentState seg, Guid id, PauseReason reason, DateTimeOffset startUtc,
        TimeSpan duration, List<EngineEffect> fx)
    {
        var pause = new PauseInterval
        {
            Id = id,
            SegmentId = seg.Id,
            StartUtc = startUtc,
            EndUtc = startUtc + duration,
            Reason = reason,
        };
        seg.Pauses.Add(pause);
        seg.PausedTotal += duration;
        fx.Add(new PauseClosed(seg.Id, Copy(pause)));
    }

    /// <summary>
    /// Cierra el segmento actual con la regla única de cierre y devuelve su instante final derivado
    /// (<c>StartUtc + Activo + Pausado</c>), que es también el inicio del segmento siguiente.
    /// </summary>
    private DateTimeOffset CloseSegment(EndReason reason, TimeSpan active, List<EngineEffect> fx)
    {
        var seg = _segment!;
        var endUtc = seg.StartUtc + active + seg.PausedTotal;
        var status = SegmentClosing.Resolve(reason, active, seg.Planned);

        if (status is null)
        {
            fx.Add(new SegmentDiscarded(seg.Id));
        }
        else
        {
            var entity = seg.ToEntity(_day!.Id);
            entity.EndUtc = endUtc;
            entity.ActualSeconds = ToSeconds(active);
            entity.Status = status.Value;
            entity.EndReason = reason;
            fx.Add(new SegmentClosed(entity));
        }

        _segment = null;
        return endUtc;
    }

    /// <summary>Abre un segmento en <paramref name="startUtc"/> con <paramref name="initialActive"/> ya contado.</summary>
    private void OpenSegment(ActivityType type, DateTimeOffset startUtc, TimeSpan initialActive, List<EngineEffect> fx)
    {
        _segment = new SegmentState
        {
            Id = Guid.NewGuid(),
            Type = type,
            StartUtc = startUtc,
            Planned = _durations.For(type),
            ActiveAtResume = initialActive,
            MonoAtResume = _clock.MonotonicTimestamp,
        };
        fx.Add(new SegmentStarted(_segment.ToEntity(_day!.Id)));
    }

    /// <summary>
    /// Cierra un comando válido: registra el instante observado (referencia de la detección de
    /// suspensión) y agrega <see cref="StateChanged"/> si hubo efectos o si cambió el estado.
    /// </summary>
    private IReadOnlyList<EngineEffect> Done(List<EngineEffect> fx, TimerState before, bool forceStateChanged = false)
    {
        _observedWall = _clock.UtcNow;
        _observedMono = _clock.MonotonicTimestamp;
        _expectedTick = TimeUntilDeadline() is { } wait ? new MonoDeadline(_observedMono, wait) : null;

        if (fx.Count > 0 || _state != before || forceStateChanged) fx.Add(StateChanged.Instance);
        return fx;
    }

    private static TimeSpan Clamp(TimeSpan value, TimeSpan min, TimeSpan max) =>
        value < min ? min : value > max ? max : value;

    private static int ToSeconds(TimeSpan t) => (int)(t.Ticks / TimeSpan.TicksPerSecond);

    private static WorkDay Copy(WorkDay d) => new()
    {
        Id = d.Id,
        LocalDate = d.LocalDate,
        StartedUtc = d.StartedUtc,
        EndedUtc = d.EndedUtc,
        ProfileSnapshot = d.ProfileSnapshot,
    };

    private static PauseInterval Copy(PauseInterval p) => new()
    {
        Id = p.Id,
        SegmentId = p.SegmentId,
        StartUtc = p.StartUtc,
        EndUtc = p.EndUtc,
        Reason = p.Reason,
    };

    /// <summary>Vencimiento medido en tiempo monotónico: <paramref name="After"/> desde <paramref name="FromMono"/>.</summary>
    private sealed record MonoDeadline(long FromMono, TimeSpan After)
    {
        /// <summary>Tiempo que falta (negativo si ya venció).</summary>
        public TimeSpan Remaining(IClock clock) => After - clock.Between(FromMono, clock.MonotonicTimestamp);
    }

    /// <param name="DerivedStartUtc">Inicio en la línea de tiempo derivada del segmento.</param>
    /// <param name="WallStartUtc">Referencia de pared para medir la duración (retroactiva en Idle).</param>
    /// <param name="ResumeTo">Estado al que vuelve el motor al reanudar.</param>
    private sealed record OpenPauseState(
        Guid Id, PauseReason Reason, DateTimeOffset DerivedStartUtc, DateTimeOffset WallStartUtc, TimerState ResumeTo);

    /// <summary>Estado mutable del segmento en curso (las entidades emitidas son copias).</summary>
    private sealed class SegmentState
    {
        public Guid Id { get; init; }
        public ActivityType Type { get; init; }
        public DateTimeOffset StartUtc { get; init; }
        public TimeSpan Planned { get; set; }

        /// <summary>Tiempo activo acumulado hasta el último inicio/reanudación (congelado mientras está en pausa).</summary>
        public TimeSpan ActiveAtResume { get; set; }

        /// <summary>Marca monotónica del último inicio/reanudación.</summary>
        public long MonoAtResume { get; set; }

        /// <summary>Suma de las pausas cerradas (diferencia de pared).</summary>
        public TimeSpan PausedTotal { get; set; }

        public List<PauseInterval> Pauses { get; } = [];
        public OpenPauseState? OpenPause { get; set; }
        public bool EarlyNotified { get; set; }
        public bool DueNotified { get; set; }
        public MonoDeadline? Snooze { get; set; }

        public ActivitySegment ToEntity(Guid workDayId) => new()
        {
            Id = Id,
            WorkDayId = workDayId,
            Type = Type,
            StartUtc = StartUtc,
            PlannedSeconds = ToSeconds(Planned),
            PausedSeconds = ToSeconds(PausedTotal),
            Pauses = Pauses.Select(Copy).ToList(),
        };
    }
}
