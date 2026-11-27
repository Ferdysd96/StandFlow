using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Domain;

public class StatisticsCalculatorTests
{
    private static readonly TimeZoneInfo Z = TestZones.Minus3;

    private static DateTimeOffset L(int month, int day, int h, int m = 0)
        => new DateTimeOffset(2026, month, day, h, m, 0, TimeSpan.FromHours(-3)).ToUniversalTime();

    private static SegmentRecord Seg(ActivityType t, DateTimeOffset s, DateTimeOffset e,
        SegmentStatus st = SegmentStatus.Completed, EndReason? r = EndReason.PlannedTransition,
        params PauseSpan[] pauses)
    {
        var paused = (int)pauses.Sum(p => (p.EndUtc - p.StartUtc).TotalSeconds);
        var actual = (int)(e - s).TotalSeconds - paused;
        return new SegmentRecord(Guid.NewGuid(), t, s, e, actual, actual, paused, st, r, false, pauses);
    }

    private static StatisticsResult Compute(IReadOnlyList<SegmentRecord> segs, DateOnly from, DateOnly to, int goalMin = 120)
        => StatisticsCalculator.Compute(segs, from, to, Z, TimeSpan.FromMinutes(goalMin));

    [Fact]
    public void Segment_crossing_midnight_is_split()
    {
        var r = Compute([Seg(ActivityType.Standing, L(11, 30, 23, 30), L(12, 1, 0, 30))],
            new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 1));
        Assert.Equal(TimeSpan.FromMinutes(30), r.Days[0].Standing);
        Assert.Equal(TimeSpan.FromMinutes(30), r.Days[1].Standing);
    }

    [Fact]
    public void Pauses_excluded()
    {
        var r = Compute([Seg(ActivityType.Sitting, L(11, 30, 10), L(11, 30, 11),
            pauses: new PauseSpan(L(11, 30, 10, 20), L(11, 30, 10, 40), PauseReason.Manual))],
            new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(TimeSpan.FromMinutes(40), r.TotalSitting);
    }

    [Fact]
    public void Goal_met_per_day()
    {
        var segs = new[]
        {
            Seg(ActivityType.Standing, L(11, 30, 9), L(11, 30, 10)),
            Seg(ActivityType.Standing, L(11, 30, 11), L(11, 30, 12)),
        };
        var r = Compute(segs, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30), goalMin: 120);
        Assert.Equal(1, r.GoalsMet);
        Assert.True(r.Days[0].StandingGoalMet);
        var r2 = Compute(segs, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30), goalMin: 121);
        Assert.Equal(0, r2.GoalsMet);
        var r3 = Compute(segs, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30), goalMin: 0);
        Assert.Equal(0, r3.GoalsMet);
    }

    [Fact]
    public void Compliance_excludes_reset_and_day_end()
    {
        var segs = new List<SegmentRecord>();
        var t = L(11, 30, 8);
        void Add(SegmentStatus st, EndReason? er)
        {
            segs.Add(Seg(ActivityType.Sitting, t, t.AddMinutes(10), st, er));
            t = t.AddMinutes(10);
        }
        for (var i = 0; i < 3; i++) Add(SegmentStatus.Completed, EndReason.PlannedTransition);
        Add(SegmentStatus.Skipped, EndReason.Skip);
        Add(SegmentStatus.EndedEarly, EndReason.Reset);
        Add(SegmentStatus.EndedEarly, EndReason.DayEnded);
        var r = Compute(segs, new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(3, r.Completed);
        Assert.Equal(1, r.Skipped);
        Assert.Equal(0, r.EndedEarly);
        Assert.Equal(75.0, r.CompliancePercent, 6);
    }

    [Fact]
    public void EndedEarly_by_manual_switch_counts_against_compliance()
    {
        var r = Compute([
            Seg(ActivityType.Sitting, L(11, 30, 8), L(11, 30, 9)),
            Seg(ActivityType.Standing, L(11, 30, 9), L(11, 30, 10), SegmentStatus.EndedEarly, EndReason.ManualSwitch)],
            new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(1, r.EndedEarly);
        Assert.Equal(50.0, r.CompliancePercent, 6);
    }

    [Fact]
    public void Empty_range_no_division_by_zero()
    {
        var r = Compute([], new DateOnly(2026, 11, 24), new DateOnly(2026, 11, 30));
        Assert.Equal(TimeSpan.Zero, r.TotalSitting);
        Assert.Equal(TimeSpan.Zero, r.TotalStanding);
        Assert.Equal(TimeSpan.Zero, r.TotalMovement);
        Assert.Equal(0, r.CompliancePercent);
        Assert.Equal(TimeSpan.Zero, r.AvgSitting);
        Assert.Equal(0, r.DaysWithActivity);
        Assert.Equal(7, r.Days.Count);
    }

    [Fact]
    public void Averages_over_active_days_only()
    {
        var r = Compute([
            Seg(ActivityType.Sitting, L(11, 24, 9), L(11, 24, 10)),
            Seg(ActivityType.Sitting, L(11, 26, 9), L(11, 26, 10))],
            new DateOnly(2026, 11, 24), new DateOnly(2026, 11, 30));
        Assert.Equal(2, r.DaysWithActivity);
        Assert.Equal(TimeSpan.FromMinutes(60), r.AvgSitting);
    }

    [Fact]
    public void InProgress_counts_time_not_sessions()
    {
        var r = Compute([Seg(ActivityType.Sitting, L(11, 30, 9), L(11, 30, 9, 20), SegmentStatus.InProgress, null)],
            new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(TimeSpan.FromMinutes(20), r.TotalSitting);
        Assert.Equal(0, r.Completed);
        Assert.Equal(0, r.CompliancePercent);
    }

    [Fact]
    public void Legacy_inconsistent_pauses_are_scaled_to_ActualSeconds()
    {
        var s = new SegmentRecord(Guid.NewGuid(), ActivityType.Sitting, L(11, 30, 10), L(11, 30, 11),
            3600, 2700, 900, SegmentStatus.Completed, EndReason.PlannedTransition, false, []);
        var r = Compute([s], new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(TimeSpan.FromMinutes(45), r.TotalSitting);
    }

    [Fact]
    public void Counts_only_segments_starting_in_range()
    {
        var r = Compute([Seg(ActivityType.Standing, L(11, 29, 23, 30), L(11, 30, 0, 30))],
            new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 30));
        Assert.Equal(TimeSpan.FromMinutes(30), r.TotalStanding);
        Assert.Equal(0, r.Completed);
    }
}
