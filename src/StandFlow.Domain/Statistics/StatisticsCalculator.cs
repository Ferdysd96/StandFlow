namespace StandFlow.Domain.Statistics;

public static class StatisticsCalculator
{
    private static readonly EndReason[] ExcludedFromCompliance =
        [EndReason.Reset, EndReason.DayEnded, EndReason.DayAutoEnded, EndReason.RecoveredAfterCrash];

    public static StatisticsResult Compute(IReadOnlyList<SegmentRecord> segs, DateOnly from, DateOnly to,
        TimeZoneInfo zone, TimeSpan standingGoal)
    {
        var sitting = new Dictionary<DateOnly, double>();
        var standing = new Dictionary<DateOnly, double>();
        var movement = new Dictionary<DateOnly, double>();

        int completed = 0, skipped = 0, endedEarly = 0;

        foreach (var s in segs)
        {
            AddActiveTime(s, from, to, zone, sitting, standing, movement);

            if (s.Status == SegmentStatus.InProgress) continue;
            var startDate = LocalDate(s.StartUtc, zone);
            if (startDate < from || startDate > to) continue;
            if (s.EndReason is { } r && ExcludedFromCompliance.Contains(r)) continue;

            switch (s.Status)
            {
                case SegmentStatus.Completed: completed++; break;
                case SegmentStatus.Skipped: skipped++; break;
                case SegmentStatus.EndedEarly: endedEarly++; break;
            }
        }

        var days = new List<DayStats>();
        int daysWithActivity = 0, goalsMet = 0;
        double totSit = 0, totStand = 0, totMove = 0;
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            var si = sitting.GetValueOrDefault(d);
            var st = standing.GetValueOrDefault(d);
            var mo = movement.GetValueOrDefault(d);
            var goalMet = standingGoal > TimeSpan.Zero && st >= standingGoal.TotalSeconds - 0.5;
            days.Add(new DayStats(d, Span(si), Span(st), Span(mo), goalMet));
            if (si + st + mo > 0) daysWithActivity++;
            if (goalMet) goalsMet++;
            totSit += si; totStand += st; totMove += mo;
        }

        TimeSpan Avg(double total) => daysWithActivity == 0 ? TimeSpan.Zero : Span(total / daysWithActivity);

        var denom = completed + skipped + endedEarly;
        var compliance = denom == 0 ? 0.0 : completed * 100.0 / denom;

        return new StatisticsResult(from, to, Span(totSit), Span(totStand), Span(totMove),
            Avg(totSit), Avg(totStand), Avg(totMove), daysWithActivity, goalsMet,
            completed, skipped, endedEarly, compliance, days);
    }

    private static TimeSpan Span(double seconds) => TimeSpan.FromSeconds(Math.Round(seconds, 3));

    private static DateOnly LocalDate(DateTimeOffset utc, TimeZoneInfo zone)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, zone).DateTime);

    private static DateTimeOffset LocalMidnightUtc(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static void AddActiveTime(SegmentRecord s, DateOnly from, DateOnly to, TimeZoneInfo zone,
        Dictionary<DateOnly, double> sitting, Dictionary<DateOnly, double> standing, Dictionary<DateOnly, double> movement)
    {
        var intervals = ActiveIntervals.Of(s);
        if (intervals.Count == 0) return;

        // Datos legados: si el cálculo por pausas no cuadra con ActualSeconds, se escala (salvo en curso).
        var factor = 1.0;
        if (s.Status != SegmentStatus.InProgress)
        {
            var computed = intervals.Sum(i => (i.End - i.Start).TotalSeconds);
            if (computed > 0 && Math.Abs(computed - s.ActualSeconds) > 1) factor = s.ActualSeconds / computed;
        }

        var target = s.Type switch
        {
            ActivityType.Sitting => sitting,
            ActivityType.Standing => standing,
            _ => movement,
        };

        foreach (var (start, end) in intervals)
        {
            var day = LocalDate(start, zone);
            var cursor = start;
            while (cursor < end)
            {
                var dayEnd = LocalMidnightUtc(day.AddDays(1), zone);
                var pieceEnd = dayEnd < end ? dayEnd : end;
                if (day >= from && day <= to)
                    target[day] = target.GetValueOrDefault(day) + (pieceEnd - cursor).TotalSeconds * factor;
                cursor = pieceEnd;
                day = day.AddDays(1);
            }
        }
    }
}
