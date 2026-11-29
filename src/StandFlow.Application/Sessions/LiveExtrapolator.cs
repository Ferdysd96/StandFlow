using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Time;

namespace StandFlow.Application.Sessions;

/// <summary>Vista de la sesión extrapolada al instante actual.</summary>
/// <param name="SinceComputed">Tiempo monotónico desde <see cref="SessionSnapshotView.ComputedAtTimestamp"/> (0 sin jornada).</param>
/// <param name="TodaySegments">Segmentos de hoy con el en curso (y, en pausa, su pausa abierta) alargado hasta ahora.</param>
public sealed record LiveSessionView(
    TimeSpan Active,
    TimeSpan Remaining,
    TimeSpan Overtime,
    double Progress,
    TimeSpan TodaySitting,
    TimeSpan TodayStanding,
    TimeSpan TodayMovement,
    double GoalProgress,
    double MovementGoalProgress,
    IReadOnlyList<SegmentRecord> TodaySegments,
    TimeSpan SinceComputed);

/// <summary>
/// <see cref="SessionService.Current"/> solo se recalcula en comandos y checkpoints (≤ 60 s). Para un reloj por
/// segundo se suma el tiempo monotónico transcurrido desde que se calculó la vista: en Running y AwaitingConfirmation
/// avanza el activo (y el total de hoy de la actividad en curso); en pausa o sin jornada no avanza.
/// </summary>
public static class LiveExtrapolator
{
    // El fin de la pausa abierta y el del segmento se derivan por caminos distintos: se tolera un segundo.
    private static readonly TimeSpan OpenPauseTolerance = TimeSpan.FromSeconds(1);

    public static LiveSessionView Extrapolate(SessionSnapshotView v, IClock clock)
    {
        var e = v.Engine;
        var since = e.State == TimerState.Idle
            ? TimeSpan.Zero
            : Max(clock.Between(v.ComputedAtTimestamp, clock.MonotonicTimestamp), TimeSpan.Zero);
        var counting = e.State is TimerState.Running or TimerState.AwaitingConfirmation;
        var delta = counting ? since : TimeSpan.Zero;

        var active = e.Active + delta;
        var remaining = Max(e.Planned - active, TimeSpan.Zero);
        var overtime = Max(active - e.Planned, TimeSpan.Zero);
        var progress = e.Planned > TimeSpan.Zero ? Math.Clamp(active / e.Planned, 0, 1) : 0;

        var sitting = v.TodaySitting + (e.Current == ActivityType.Sitting ? delta : TimeSpan.Zero);
        var standing = v.TodayStanding + (e.Current == ActivityType.Standing ? delta : TimeSpan.Zero);
        var movement = v.TodayMovement + (e.Current == ActivityType.Movement ? delta : TimeSpan.Zero);
        var goal = v.StandingGoal > TimeSpan.Zero ? Math.Clamp(standing / v.StandingGoal, 0, 1) : 0;
        var movementGoal = v.MovementGoal > TimeSpan.Zero ? Math.Clamp(movement / v.MovementGoal, 0, 1) : 0;

        var segments = v.TodaySegments;
        if (since > TimeSpan.Zero && e.SegmentId is { } liveId)
        {
            var paused = e.State == TimerState.Paused;
            segments = segments.Select(s => s.Id == liveId ? Extend(s, since, paused) : s).ToList();
        }

        return new LiveSessionView(active, remaining, overtime, progress, sitting, standing, movement, goal,
            movementGoal, segments, since);
    }

    private static SegmentRecord Extend(SegmentRecord s, TimeSpan elapsed, bool paused)
    {
        var end = s.EndUtc + elapsed;
        if (!paused) return s with { EndUtc = end };

        var openFrom = s.EndUtc - OpenPauseTolerance;
        return s with
        {
            EndUtc = end,
            Pauses = s.Pauses.Select(p => p.EndUtc >= openFrom ? p with { EndUtc = end } : p).ToList(),
        };
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
