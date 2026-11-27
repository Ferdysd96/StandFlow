using System.Text.Json;

using StandFlow.Domain.Entities;
using StandFlow.Domain.Time;

namespace StandFlow.Domain.Timer;

/// <summary>
/// Máquina de estados pura del temporizador (§6). Mide el tiempo activo con el reloj monotónico,
/// deriva los instantes de pared de cada segmento y devuelve efectos en vez de persistir o notificar.
/// Los comandos inválidos para el estado actual devuelven una lista vacía.
/// </summary>
public sealed class TimerEngine
{
    private readonly IClock _clock;
    private EngineSettings _settings;
    private RoutineDurations _durations;

    private TimerState _state = TimerState.Idle;
    private WorkDay? _day;
    private SegmentState? _segment;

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
                PauseReason: null,
                active,
                planned,
                Remaining: active < planned ? planned - active : TimeSpan.Zero,
                Overtime: active > planned ? active - planned : TimeSpan.Zero,
                _day.Id,
                _segment.Id,
                _segment.StartUtc,
                _day.LocalDate,
                StateBeforePause: null);
        }
    }

    public IReadOnlyList<EngineEffect> StartDay(ActivityType initial)
    {
        if (_state != TimerState.Idle) return [];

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
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> Confirm()
    {
        if (_state != TimerState.AwaitingConfirmation) return [];

        var fx = new List<EngineEffect>();
        CloseAndOpen(EndReason.PlannedTransition, NextType, fx);
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> Snooze(TimeSpan duration)
    {
        if (_state != TimerState.AwaitingConfirmation || _segment is null || duration <= TimeSpan.Zero) return [];

        _segment.SnoozeUntilUtc = _clock.UtcNow + duration;
        return [StateChanged.Instance];
    }

    public IReadOnlyList<EngineEffect> Extend(TimeSpan amount)
    {
        if (_segment is null || amount <= TimeSpan.Zero) return [];

        switch (_state)
        {
            case TimerState.Running:
                _segment.Planned += amount;
                break;
            case TimerState.AwaitingConfirmation:
                // N minutos desde ahora: el sobretiempo ya transcurrido queda dentro de lo planificado.
                _segment.Planned = Active + amount;
                _segment.DueNotified = false;
                _segment.SnoozeUntilUtc = null;
                _state = TimerState.Running;
                break;
            default:
                return [];
        }

        return [StateChanged.Instance];
    }

    public IReadOnlyList<EngineEffect> Skip()
    {
        if (!IsCounting) return [];

        var fx = new List<EngineEffect>();
        CloseAndOpen(EndReason.Skip, NextType, fx);
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> SwitchTo(ActivityType type)
    {
        if (!IsCounting || _segment is null || _segment.Type == type) return [];

        var fx = new List<EngineEffect>();
        CloseAndOpen(EndReason.ManualSwitch, type, fx);
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> Reset()
    {
        if (_state != TimerState.Running || _segment is null) return [];

        var fx = new List<EngineEffect>();
        CloseAndOpen(EndReason.Reset, _segment.Type, fx);
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> EndDay()
    {
        if (_state == TimerState.Idle || _day is null) return [];

        var fx = new List<EngineEffect>();
        var endUtc = CloseSegment(EndReason.DayEnded, Active, fx);
        _day.EndedUtc = endUtc;
        fx.Add(new DayEnded(_day.Id, endUtc, EndReason.DayEnded));

        _day = null;
        _segment = null;
        _state = TimerState.Idle;
        return Done(fx);
    }

    public IReadOnlyList<EngineEffect> Tick()
    {
        var fx = new List<EngineEffect>();
        switch (_state)
        {
            case TimerState.Running:
                EvaluateRunning(fx);
                break;
            case TimerState.AwaitingConfirmation:
                EvaluateSnooze(fx);
                break;
        }

        return Done(fx);
    }

    /// <summary>Próximo instante de pared en que <see cref="Tick"/> tiene algo que hacer, o null.</summary>
    public DateTimeOffset? NextDeadlineUtc()
    {
        if (_segment is null) return null;

        var now = _clock.UtcNow;
        switch (_state)
        {
            case TimerState.Running:
            {
                var active = Active;
                var planned = _segment.Planned;
                if (!_segment.EarlyNotified && EarlyReminderApplies(planned))
                {
                    var early = planned - _settings.EarlyReminder;
                    if (active < early) return now + (early - active);
                }

                return active < planned ? now + (planned - active) : now;
            }
            case TimerState.AwaitingConfirmation:
                return _segment.SnoozeUntilUtc;
            default:
                return null;
        }
    }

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
            return _segment.ActiveAtResume + _clock.Between(_segment.MonoAtResume, _clock.MonotonicTimestamp);
        }
    }

    private bool EarlyReminderApplies(TimeSpan planned) =>
        _settings.EarlyReminder > TimeSpan.Zero && planned > _settings.EarlyReminder;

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
            var closedId = seg.Id;
            var closedType = seg.Type;
            var next = NextType;
            var endUtc = CloseSegment(EndReason.AutoTransition, seg.Planned, fx);
            OpenSegment(next, endUtc, active - seg.Planned, fx);
            fx.Add(new NotificationDue(NotificationKind.TransitionDue, closedId, closedType, next));

            if (_segment.Planned <= TimeSpan.Zero) return;
        }
    }

    private void EvaluateSnooze(List<EngineEffect> fx)
    {
        if (_segment is not { SnoozeUntilUtc: { } until } seg || _clock.UtcNow < until) return;

        seg.SnoozeUntilUtc = null;
        fx.Add(new NotificationDue(NotificationKind.TransitionReminder, seg.Id, seg.Type, NextType));
    }

    private void CloseAndOpen(EndReason reason, ActivityType nextType, List<EngineEffect> fx)
    {
        var endUtc = CloseSegment(reason, Active, fx);
        OpenSegment(nextType, endUtc, TimeSpan.Zero, fx);
        _state = TimerState.Running;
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

    private static IReadOnlyList<EngineEffect> Done(List<EngineEffect> fx)
    {
        if (fx.Count > 0) fx.Add(StateChanged.Instance);
        return fx;
    }

    private static int ToSeconds(TimeSpan t) => (int)(t.Ticks / TimeSpan.TicksPerSecond);

    private static WorkDay Copy(WorkDay d) => new()
    {
        Id = d.Id,
        LocalDate = d.LocalDate,
        StartedUtc = d.StartedUtc,
        EndedUtc = d.EndedUtc,
        ProfileSnapshot = d.ProfileSnapshot,
    };

    /// <summary>Estado mutable del segmento en curso (las entidades emitidas son copias).</summary>
    private sealed class SegmentState
    {
        public Guid Id { get; init; }
        public ActivityType Type { get; init; }
        public DateTimeOffset StartUtc { get; init; }
        public TimeSpan Planned { get; set; }

        /// <summary>Tiempo activo acumulado hasta el último inicio/reanudación.</summary>
        public TimeSpan ActiveAtResume { get; set; }

        /// <summary>Marca monotónica del último inicio/reanudación.</summary>
        public long MonoAtResume { get; set; }

        /// <summary>Suma de las pausas cerradas (diferencia de pared).</summary>
        public TimeSpan PausedTotal { get; set; }

        public List<PauseInterval> Pauses { get; } = [];
        public bool EarlyNotified { get; set; }
        public bool DueNotified { get; set; }
        public DateTimeOffset? SnoozeUntilUtc { get; set; }

        public ActivitySegment ToEntity(Guid workDayId) => new()
        {
            Id = Id,
            WorkDayId = workDayId,
            Type = Type,
            StartUtc = StartUtc,
            PlannedSeconds = ToSeconds(Planned),
            PausedSeconds = ToSeconds(PausedTotal),
            Pauses = Pauses.Select(p => new PauseInterval
            {
                Id = p.Id,
                SegmentId = p.SegmentId,
                StartUtc = p.StartUtc,
                EndUtc = p.EndUtc,
                Reason = p.Reason,
            }).ToList(),
        };
    }
}
