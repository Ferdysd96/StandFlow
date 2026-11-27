using StandFlow.Domain;
using static StandFlow.Tests.Application.MonitorHarness;

namespace StandFlow.Tests.Application;

public class SystemEventsBridgeTests
{
    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    [Fact]
    public async Task lock_unlock_bridge()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();

        await h.RunForAsync(M(10));
        h.Events.Lock();
        await bridge.Completion;
        Assert.Equal(TimerState.Paused, h.Session.Current.Engine.State);
        Assert.Equal(PauseReason.Lock, h.Session.Current.Engine.PauseReason);

        await h.RunForAsync(M(3));
        h.Events.Unlock();
        await bridge.Completion;
        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
        Assert.Equal(M(10), h.Session.Current.Engine.Active);
    }

    [Fact]
    public async Task lock_respects_pause_on_lock_setting()
    {
        await using var h = await CreateAsync(LocalUtc(9), s => s.PauseOnLock = false);
        await h.StartDayAsync();
        var bridge = h.Bridge();

        h.Events.Lock();
        await bridge.Completion;

        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
    }

    [Fact]
    public async Task suspend_resume_bridge()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();

        await h.RunForAsync(M(10));
        h.Events.Suspend();
        // Sin esperar la cola: el manejador de suspensión ya esperó a que la pausa quedara guardada.
        Assert.Equal(PauseReason.Suspend, h.Session.Current.Engine.PauseReason);
        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.NotNull(snap);
        Assert.Contains("\"Suspend\"", snap.EngineJson);

        h.Clock.Sleep(M(30), monotonicIncludesSleep: false);
        h.Events.Resume();
        await bridge.Completion;
        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
        Assert.Equal(M(10), h.Session.Current.Engine.Active);
    }

    [Fact]
    public async Task events_dispatched_in_order()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();

        h.Events.Lock();
        h.Events.Unlock();
        h.Events.Suspend();
        await bridge.Completion;

        Assert.Equal(PauseReason.Suspend, h.Session.Current.Engine.PauseReason);
    }

    [Fact]
    public async Task time_changed_refreshes_zone_then_reanchors()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();
        var log = new List<string>();
        h.TimeZone.OnRefresh = () => log.Add("refresh");
        h.Session.Changed += (_, _) => log.Add("changed");

        h.Events.ChangeTime();
        await bridge.Completion;

        Assert.Equal(["refresh", "changed"], log);
    }

    [Fact]
    public async Task dispose_unsubscribes()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();
        Assert.True(h.Events.HasSubscribers);

        bridge.Dispose();
        Assert.False(h.Events.HasSubscribers);
        h.Events.Lock();
        await bridge.Completion;
        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
    }

    [Fact]
    public async Task failure_is_logged_not_thrown()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var bridge = h.Bridge();
        h.TimeZone.OnRefresh = () => throw new InvalidOperationException("fallo simulado");

        h.Events.ChangeTime();
        await bridge.Completion; // no lanza

        h.Events.Lock();
        await bridge.Completion;
        Assert.Equal(PauseReason.Lock, h.Session.Current.Engine.PauseReason);
    }
}
