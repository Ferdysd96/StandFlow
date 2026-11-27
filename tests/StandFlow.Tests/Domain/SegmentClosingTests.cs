using StandFlow.Domain;
using StandFlow.Domain.Timer;
using static StandFlow.Domain.EndReason;
using static StandFlow.Domain.SegmentStatus;

namespace StandFlow.Tests.Domain;

public class SegmentClosingTests
{
    private static readonly TimeSpan Planned = TimeSpan.FromMinutes(30);
    private static TimeSpan S(double s) => TimeSpan.FromSeconds(s);

    [Theory]
    [InlineData(Skip, 31 * 60, Completed)]
    [InlineData(ManualSwitch, 30 * 60, Completed)]
    [InlineData(EndReason.DayEnded, 45 * 60, Completed)]
    [InlineData(PlannedTransition, 30 * 60, Completed)]
    [InlineData(AutoTransition, 30 * 60, Completed)]
    [InlineData(Skip, 10 * 60, Skipped)]
    [InlineData(Skip, 20, Skipped)]
    [InlineData(ManualSwitch, 10 * 60, EndedEarly)]
    [InlineData(Reset, 10 * 60, EndedEarly)]
    [InlineData(EndReason.DayEnded, 10 * 60, EndedEarly)]
    [InlineData(DayAutoEnded, 10 * 60, EndedEarly)]
    [InlineData(RecoveredAfterCrash, 10 * 60, Interrupted)]
    public void Resolve_returns_status(EndReason reason, int activeSeconds, SegmentStatus expected)
        => Assert.Equal(expected, SegmentClosing.Resolve(reason, S(activeSeconds), Planned));

    [Theory]
    [InlineData(ManualSwitch)]
    [InlineData(Reset)]
    public void Resolve_discards_short_segments(EndReason reason)
        => Assert.Null(SegmentClosing.Resolve(reason, S(29), Planned));
}
