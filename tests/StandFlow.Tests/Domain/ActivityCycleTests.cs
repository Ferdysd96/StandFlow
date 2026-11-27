using StandFlow.Domain;
using StandFlow.Domain.Timer;
using static StandFlow.Domain.ActivityType;

namespace StandFlow.Tests.Domain;

public class ActivityCycleTests
{
    [Theory]
    [InlineData(Sitting, true, Standing)]
    [InlineData(Standing, true, Movement)]
    [InlineData(Movement, true, Sitting)]
    [InlineData(Standing, false, Sitting)]
    [InlineData(Sitting, false, Standing)]
    public void Next_follows_cycle(ActivityType cur, bool mov, ActivityType expected)
        => Assert.Equal(expected, ActivityCycle.Next(cur, mov));

    [Fact]
    public void Moderate_durations_are_60_30_5()
    {
        var d = RoutineDurations.Moderate;
        Assert.Equal(TimeSpan.FromMinutes(60), d.For(Sitting));
        Assert.Equal(TimeSpan.FromMinutes(30), d.For(Standing));
        Assert.Equal(TimeSpan.FromMinutes(5), d.For(Movement));
    }
}
