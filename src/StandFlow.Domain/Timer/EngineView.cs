namespace StandFlow.Domain.Timer;

/// <summary>Instantánea de solo lectura del estado del motor para la UI y la capa de aplicación.</summary>
/// <param name="Remaining">Tiempo hasta lo planificado (≥ 0).</param>
/// <param name="Overtime">Tiempo activo por encima de lo planificado (≥ 0).</param>
public record EngineView(
    TimerState State,
    ActivityType? Current,
    ActivityType? Next,
    PauseReason? PauseReason,
    TimeSpan Active,
    TimeSpan Planned,
    TimeSpan Remaining,
    TimeSpan Overtime,
    Guid? WorkDayId,
    Guid? SegmentId,
    DateTimeOffset? SegmentStartUtc,
    DateOnly? WorkDayDate,
    ActivityType? StateBeforePause)
{
    public static EngineView Idle { get; } = new(
        TimerState.Idle, null, null, null, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero,
        null, null, null, null, null);
}
