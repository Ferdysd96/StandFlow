using StandFlow.Domain.Policies;
using StandFlow.Domain.Timer;

namespace StandFlow.Tests.Domain;

public class RoutineEstimatorTests
{
    private static TimeSpan M(int m) => TimeSpan.FromMinutes(m);

    [Fact]
    public void Estimate_moderate_9h()
    {
        var e = RoutineEstimator.Estimate(RoutineDurations.Moderate, TimeSpan.FromHours(9), M(120));
        Assert.Equal(M(360), e.Sitting);
        Assert.Equal(M(155), e.Standing);
        Assert.Equal(M(25), e.Movement);
        Assert.True(e.MeetsStandingGoal);
    }

    [Fact]
    public void Estimate_beginner_8h()
    {
        var d = new RoutineDurations(M(45), M(10), M(5), true);
        var e = RoutineEstimator.Estimate(d, TimeSpan.FromHours(8), M(120));
        Assert.Equal(M(360), e.Sitting);
        Assert.Equal(M(80), e.Standing);
        Assert.Equal(M(40), e.Movement);
        Assert.False(e.MeetsStandingGoal);
    }

    [Fact]
    public void Estimate_without_movement_uses_two_step_cycle()
    {
        var d = new RoutineDurations(M(60), M(30), M(5), false);
        var e = RoutineEstimator.Estimate(d, M(180), M(60));
        Assert.Equal(M(120), e.Sitting);
        Assert.Equal(M(60), e.Standing);
        Assert.Equal(TimeSpan.Zero, e.Movement);
        Assert.Equal(1.0, e.SittingPct + e.StandingPct + e.MovementPct, 6);
    }
}
