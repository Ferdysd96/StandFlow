using Microsoft.Extensions.DependencyInjection;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Time;
using StandFlow.Infrastructure;
using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public class PlatformRegistrationTests
{
    [Fact]
    public void time_zone_refresher_is_the_system_clock_singleton()
    {
        using var sp = new ServiceCollection().AddStandFlowPlatform(@"C:\StandFlow\StandFlow.exe").BuildServiceProvider();

        var clock = sp.GetRequiredService<IClock>();
        var refresher = sp.GetRequiredService<ITimeZoneRefresher>();

        Assert.IsType<SystemClock>(clock);
        Assert.Same(clock, refresher);
        refresher.Refresh();
        Assert.Equal(TimeZoneInfo.Local.Id, clock.LocalZone.Id);
    }
}
