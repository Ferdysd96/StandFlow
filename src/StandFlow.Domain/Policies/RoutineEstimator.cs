using StandFlow.Domain.Timer;

namespace StandFlow.Domain.Policies;

public record RoutineEstimate(
    TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement,
    double SittingPct, double StandingPct, double MovementPct,
    bool MeetsStandingGoal);

public static class RoutineEstimator
{
    public static RoutineEstimate Estimate(RoutineDurations d, TimeSpan workday, TimeSpan standingGoal)
    {
        var cycle = new List<(ActivityType Type, TimeSpan Len)>
        {
            (ActivityType.Sitting, d.Sitting),
            (ActivityType.Standing, d.Standing),
        };
        if (d.MovementEnabled) cycle.Add((ActivityType.Movement, d.Movement));

        var total = TimeSpan.Zero;
        foreach (var (_, len) in cycle) total += len;

        long sit = 0, stand = 0, move = 0;
        if (workday > TimeSpan.Zero && total > TimeSpan.Zero)
        {
            var full = workday.Ticks / total.Ticks;
            var remaining = workday.Ticks - full * total.Ticks;
            foreach (var (type, len) in cycle)
            {
                var part = Math.Min(len.Ticks, remaining);
                remaining -= part;
                var ticks = len.Ticks * full + part;
                switch (type)
                {
                    case ActivityType.Sitting: sit = ticks; break;
                    case ActivityType.Standing: stand = ticks; break;
                    default: move = ticks; break;
                }
            }
        }

        double Pct(long t) => workday > TimeSpan.Zero ? (double)t / workday.Ticks : 0;
        return new RoutineEstimate(
            TimeSpan.FromTicks(sit), TimeSpan.FromTicks(stand), TimeSpan.FromTicks(move),
            Pct(sit), Pct(stand), Pct(move),
            TimeSpan.FromTicks(stand) >= standingGoal);
    }
}
