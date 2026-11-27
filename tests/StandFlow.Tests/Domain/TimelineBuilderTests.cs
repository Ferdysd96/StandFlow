using StandFlow.Domain;
using StandFlow.Domain.Statistics;

namespace StandFlow.Tests.Domain;

public class TimelineBuilderTests
{
    private static DateTimeOffset U(int h, int m = 0) => new(2026, 11, 30, h, m, 0, TimeSpan.Zero);

    private static SegmentRecord Seg(ActivityType t, DateTimeOffset s, DateTimeOffset e, params PauseSpan[] p)
        => new(Guid.NewGuid(), t, s, e, 0, 0, 0, SegmentStatus.Completed, EndReason.PlannedTransition, false, p);

    [Fact]
    public void Timeline_blocks()
    {
        var blocks = TimelineBuilder.Build(
            [Seg(ActivityType.Sitting, U(9), U(10), new PauseSpan(U(9, 30), U(9, 45), PauseReason.Manual))],
            U(9), U(18));
        Assert.Equal(3, blocks.Count);
        Assert.Equal(0.0, blocks[0].StartFraction, 0.001);
        Assert.Equal(0.0556, blocks[0].WidthFraction, 0.001);
        Assert.Equal(ActivityType.Sitting, blocks[0].Type);
        Assert.Equal(0.0556, blocks[1].StartFraction, 0.001);
        Assert.Equal(0.0278, blocks[1].WidthFraction, 0.001);
        Assert.Null(blocks[1].Type);
        Assert.Equal(0.0833, blocks[2].StartFraction, 0.001);
        Assert.Equal(0.0278, blocks[2].WidthFraction, 0.001);
        Assert.Equal(ActivityType.Sitting, blocks[2].Type);
    }

    [Fact]
    public void Clips_to_window_and_ignores_outside_segments()
    {
        var blocks = TimelineBuilder.Build([
            Seg(ActivityType.Standing, U(7), U(10)),
            Seg(ActivityType.Movement, U(20), U(21)),
            Seg(ActivityType.Sitting, U(10), U(11))],
            U(9), U(13));
        Assert.Equal(2, blocks.Count);
        Assert.Equal(0.0, blocks[0].StartFraction, 0.001);
        Assert.Equal(0.25, blocks[0].WidthFraction, 0.001);
        Assert.Equal(ActivityType.Standing, blocks[0].Type);
        Assert.Equal(0.25, blocks[1].StartFraction, 0.001);
    }

    [Fact]
    public void Empty_window_yields_no_blocks()
        => Assert.Empty(TimelineBuilder.Build([Seg(ActivityType.Sitting, U(9), U(10))], U(9), U(9)));
}
