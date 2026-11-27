using StandFlow.Domain;
using StandFlow.Domain.Timer;
using static StandFlow.Tests.Application.MonitorHarness;

namespace StandFlow.Tests.Application;

public class IdleMonitorTests
{
    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    [Fact]
    public async Task idle_pauses_retroactively()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        h.IdleMonitor();

        // Último input a las 09:04; con umbral de 5 min la pausa se detecta hacia las 09:09 y se fecha a las 09:04.
        h.Idle.LastInputUtc = LocalUtc(9, 4);
        await h.RunForAsync(M(10));

        var view = h.Session.Current;
        Assert.Equal(TimerState.Paused, view.Engine.State);
        Assert.Equal(PauseReason.Idle, view.Engine.PauseReason);
        Assert.Equal(M(4), view.Engine.Active);
        var pause = Assert.Single(view.TodaySegments.Single().Pauses);
        Assert.Equal(PauseReason.Idle, pause.Reason);
        Assert.Equal(LocalUtc(9, 4), pause.StartUtc);
    }

    [Fact]
    public async Task idle_pause_detected_on_first_poll_after_threshold()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        h.IdleMonitor();

        h.Idle.LastInputUtc = LocalUtc(9);
        await h.RunForAsync(M(5) - TimeSpan.FromSeconds(1));
        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);

        await h.RunForAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(TimerState.Paused, h.Session.Current.Engine.State);
        Assert.Equal(TimeSpan.Zero, h.Session.Current.Engine.Active);
    }

    [Fact]
    public async Task idle_resumes_on_input()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        h.IdleMonitor();

        h.Idle.LastInputUtc = LocalUtc(9);
        await h.RunForAsync(M(20));
        Assert.Equal(PauseReason.Idle, h.Session.Current.Engine.PauseReason);

        h.Idle.LastInputUtc = null; // el usuario vuelve
        await h.RunForAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
        Assert.Null(h.Session.Current.Engine.PauseReason);
    }

    [Fact]
    public async Task idle_does_not_resume_manual_pause()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        h.IdleMonitor();
        await h.Session.PauseAsync();

        await h.RunForAsync(M(2));

        Assert.Equal(PauseReason.Manual, h.Session.Current.Engine.PauseReason);
        Assert.Equal(0, h.Idle.Calls);
    }

    [Fact]
    public async Task idle_disabled_by_setting()
    {
        await using var h = await CreateAsync(LocalUtc(9), s => s.IdleAutoPause = false);
        await h.StartDayAsync();
        h.IdleMonitor();

        h.Idle.LastInputUtc = LocalUtc(9);
        await h.RunForAsync(M(10));

        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
        Assert.Equal(0, h.Idle.Calls); // sin polling

        // Al activarlo vuelve a sondear y pausa desde el último input.
        var settings = h.Session.Settings;
        settings.IdleAutoPause = true;
        await h.Session.ApplySettingsAsync(settings, RoutineDurations.Moderate);
        await h.RunForAsync(TimeSpan.FromSeconds(15));

        Assert.Equal(PauseReason.Idle, h.Session.Current.Engine.PauseReason);
    }

    [Fact]
    public async Task idle_pause_still_resumes_after_setting_disabled()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        h.IdleMonitor();

        h.Idle.LastInputUtc = LocalUtc(9);
        await h.RunForAsync(M(10));
        Assert.Equal(PauseReason.Idle, h.Session.Current.Engine.PauseReason);

        var settings = h.Session.Settings;
        settings.IdleAutoPause = false;
        await h.Session.ApplySettingsAsync(settings, RoutineDurations.Moderate);
        await h.RunForAsync(M(1));
        Assert.Equal(PauseReason.Idle, h.Session.Current.Engine.PauseReason);

        h.Idle.LastInputUtc = null; // el usuario vuelve
        await h.RunForAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);

        // Ya en marcha y con la opción desactivada, deja de sondear.
        var calls = h.Idle.Calls;
        await h.RunForAsync(M(2));
        Assert.Equal(calls, h.Idle.Calls);
    }

    [Fact]
    public async Task idle_no_polling_without_open_day()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        h.IdleMonitor();

        await h.RunForAsync(M(10));
        Assert.Equal(0, h.Idle.Calls);

        await h.StartDayAsync();
        await h.RunForAsync(M(1));
        Assert.True(h.Idle.Calls > 0);

        await h.Session.EndDayAsync();
        var calls = h.Idle.Calls;
        await h.RunForAsync(M(10));
        Assert.Equal(calls, h.Idle.Calls);
    }

    [Fact]
    public async Task idle_ignored_during_movement()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        await h.Session.SwitchToAsync(ActivityType.Movement);
        h.IdleMonitor();

        h.Idle.LastInputUtc = LocalUtc(9);
        await h.RunForAsync(M(4));

        Assert.Equal(TimerState.Running, h.Session.Current.Engine.State);
        Assert.Equal(0, h.Idle.Calls);
    }

    [Fact]
    public async Task idle_dispose_stops_polling()
    {
        await using var h = await CreateAsync(LocalUtc(9));
        await h.StartDayAsync();
        var monitor = h.IdleMonitor();
        await h.RunForAsync(M(1));
        Assert.True(h.Idle.Calls > 0);

        monitor.Dispose();
        var calls = h.Idle.Calls;
        await h.RunForAsync(M(5));
        await h.Session.PauseAsync();
        await h.Session.ResumeAsync();
        await h.RunForAsync(M(1));

        Assert.Equal(calls, h.Idle.Calls);
    }
}
