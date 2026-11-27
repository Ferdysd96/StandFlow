using StandFlow.Domain;
using StandFlow.Domain.Policies;
using static StandFlow.Tests.Application.HistoryHarness;

namespace StandFlow.Tests.Application;

public class StatisticsServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stats_service_includes_live_segment()
    {
        await using var h = await CreateAsync();
        await h.SeedAsync(7, 0, 8, 0);
        await h.Session.InitializeAsync(Ct);
        await h.Session.StartDayAsync(ActivityType.Standing);
        h.Clock.Advance(TimeSpan.FromMinutes(10));
        await h.Session.RefreshTodayAsync();

        var r = await h.Stats.GetAsync(StatsPeriod.Today);

        Assert.Equal(TimeSpan.FromHours(1), r.TotalSitting);
        Assert.Equal(TimeSpan.FromMinutes(10), r.TotalStanding);
        Assert.Equal(Day, r.From);
        Assert.Equal(1, r.DaysWithActivity);
    }

    [Fact]
    public async Task Stats_without_session_uses_stored_segments()
    {
        await using var h = await CreateAsync();
        await h.SeedAsync(7, 0, 8, 0, (7, 0, 7, 10));

        var r = await h.Stats.GetAsync(StatsPeriod.Custom, Day, Day);

        Assert.Equal(TimeSpan.FromMinutes(50), r.TotalSitting);
    }
}
