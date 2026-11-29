using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using static StandFlow.Tests.Application.MonitorHarness;

namespace StandFlow.Tests.Application;

public class WorkdayGuardTests
{
    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    private static int Count(MonitorHarness h, NotificationCategory c) => h.Notifications.Shown.Count(n => n.Category == c);

    [Fact]
    public async Task guard_start_prompt_once_per_day()
    {
        await using var h = await CreateAsync(LocalUtc(8));
        h.Guard();

        await h.RunDueAsync();
        Assert.Equal(0, Count(h, NotificationCategory.StartPrompt));

        await h.RunForAsync(M(60));
        var toast = Assert.Single(h.Notifications.Shown);
        Assert.Equal(NotificationCategory.StartPrompt, toast.Category);
        Assert.Equal(NotificationComposer.StartPromptTag, toast.Tag);
        Assert.Equal(NotificationAction.StartDay, Assert.Single(toast.Buttons).Action);
        Assert.Equal(SoundCue.Reminder, Assert.Single(h.Sound.Played).Cue);

        await h.RunForAsync(M(30));
        Assert.Equal(1, Count(h, NotificationCategory.StartPrompt));

        // Comenzar desde el toast y finalizar a mano: no se vuelve a preguntar ese día.
        await h.Session.HandleActivationAsync(new NotificationActivation(NotificationAction.StartDay, null));
        Assert.Equal(ActivityType.Sitting, h.Session.Current.Engine.Current);
        await h.RunForAsync(M(30));
        await h.Session.EndDayAsync();
        await h.RunForAsync(M(60));
        Assert.Equal(1, Count(h, NotificationCategory.StartPrompt));

        // Al día siguiente, a la hora de inicio, se pregunta otra vez.
        await h.RunForAsync(LocalUtc(9, dayOffset: 1) - h.Clock.UtcNow);
        Assert.Equal(2, Count(h, NotificationCategory.StartPrompt));
    }

    [Fact]
    public async Task guard_start_prompt_on_app_start_within_hours()
    {
        await using var h = await CreateAsync(LocalUtc(9, 20));
        h.Guard(appJustStarted: true);

        await h.RunDueAsync();

        Assert.Equal(1, Count(h, NotificationCategory.StartPrompt));
    }

    [Fact]
    public async Task guard_not_just_started_waits_for_next_start()
    {
        await using var h = await CreateAsync(LocalUtc(9, 20));
        h.Guard(appJustStarted: false);

        await h.RunForAsync(M(60));
        Assert.Equal(0, Count(h, NotificationCategory.StartPrompt));

        await h.RunForAsync(LocalUtc(9, dayOffset: 1) - h.Clock.UtcNow);
        Assert.Equal(1, Count(h, NotificationCategory.StartPrompt));
    }

    [Fact]
    public async Task guard_no_start_prompt_with_open_day()
    {
        await using var h = await CreateAsync(LocalUtc(8));
        await h.StartDayAsync();
        h.Guard();

        await h.RunForAsync(M(90));

        Assert.Equal(0, Count(h, NotificationCategory.StartPrompt));
    }

    [Fact]
    public async Task guard_end_prompt_then_autoend_after_30m_idle()
    {
        await using var h = await CreateAsync(LocalUtc(17, 50));
        await h.StartDayAsync();
        var segmentId = h.Session.Current.Engine.SegmentId!.Value;
        h.Guard();

        await h.RunForAsync(M(10));
        var toast = Assert.Single(h.Notifications.Shown, n => n.Category == NotificationCategory.EndPrompt);
        Assert.Equal(NotificationComposer.EndPromptTag, toast.Tag);
        Assert.Equal([NotificationAction.EndDay, NotificationAction.KeepWorking], toast.Buttons.Select(b => b.Action));
        Assert.True(h.Session.EndPromptShown);
        Assert.True(h.Session.Current.EndPromptActive);

        await h.RunForAsync(M(5));
        h.Idle.LastInputUtc = LocalUtc(18, 5);
        await h.RunForAsync(M(29));
        Assert.NotEqual(TimerState.Idle, h.Session.Current.Engine.State);

        await h.RunForAsync(M(2));
        Assert.Equal(TimerState.Idle, h.Session.Current.Engine.State);
        var seg = await h.Db.Activity.GetSegmentAsync(segmentId, Ct);
        Assert.NotNull(seg);
        Assert.Equal(LocalUtc(18, 5), seg.EndUtc);
        Assert.Equal(EndReason.DayAutoEnded, seg.EndReason);
        Assert.Equal(1, Count(h, NotificationCategory.EndPrompt));
        Assert.Contains(NotificationComposer.EndPromptTag, h.Notifications.Removed);
    }

    [Fact]
    public async Task guard_reevaluates_when_suspend_pause_ends()
    {
        await using var h = await CreateAsync(LocalUtc(17, 50));
        await h.StartDayAsync();
        var segmentId = h.Session.Current.Engine.SegmentId!.Value;
        h.Guard();

        await h.RunForAsync(M(15));
        Assert.True(h.Session.EndPromptShown);
        h.Idle.LastInputUtc = LocalUtc(18, 5);
        await h.Session.AutoPauseAsync(PauseReason.Suspend);

        // Duerme 45 min (misma fecha) y el puente de eventos no atiende Resumed. Al despertar vencen a la vez el
        // monitor y el checkpoint de la sesión: mientras la pausa por suspensión sigue abierta el fin automático
        // se ignora, y el checkpoint la cierra (el timer corre despierto) sin esperar un evento que no llegó.
        h.Clock.Sleep(M(45), monotonicIncludesSleep: false);
        h.Events.Resume();
        await h.RunDueAsync();

        // Al salir de la suspensión el monitor reevalúa y la jornada termina en el último input.
        Assert.Equal(TimerState.Idle, h.Session.Current.Engine.State);
        var seg = await h.Db.Activity.GetSegmentAsync(segmentId, Ct);
        Assert.NotNull(seg);
        Assert.Equal(LocalUtc(18, 5), seg.EndUtc);
    }

    [Fact]
    public async Task guard_keep_working_blocks_autoend()
    {
        await using var h = await CreateAsync(LocalUtc(17, 50));
        await h.StartDayAsync();
        h.Guard();

        await h.RunForAsync(M(11));
        Assert.True(h.Session.EndPromptShown);
        await h.Session.HandleActivationAsync(new NotificationActivation(NotificationAction.KeepWorking, null));
        h.Idle.LastInputUtc = h.Clock.UtcNow;

        await h.RunForAsync(M(120));

        Assert.NotEqual(TimerState.Idle, h.Session.Current.Engine.State);
        Assert.False(h.Session.Current.EndPromptActive);
        Assert.Equal(1, Count(h, NotificationCategory.EndPrompt));
    }

    [Fact]
    public async Task guard_midnight_autoend()
    {
        await using var h = await CreateAsync(LocalUtc(22, 30));
        await h.StartDayAsync();
        var segmentId = h.Session.Current.Engine.SegmentId!.Value;
        h.Guard();

        // Usuario activo hasta medianoche: la jornada se cierra a las 23:59:59.
        await h.RunForAsync(M(91));

        Assert.Equal(TimerState.Idle, h.Session.Current.Engine.State);
        var seg = await h.Db.Activity.GetSegmentAsync(segmentId, Ct);
        Assert.NotNull(seg);
        Assert.Equal(LocalUtc(23, 59, 59), seg.EndUtc);
        Assert.Equal(EndReason.DayAutoEnded, seg.EndReason);

        // Pasada la medianoche no se crea jornada ni se vuelve a preguntar por el fin.
        await h.RunForAsync(M(60));
        Assert.Equal(TimerState.Idle, h.Session.Current.Engine.State);
        Assert.Equal(1, Count(h, NotificationCategory.EndPrompt));
    }

    [Fact]
    public async Task guard_midnight_autoend_at_last_input_when_idle()
    {
        await using var h = await CreateAsync(LocalUtc(22, 30));
        await h.StartDayAsync();
        var segmentId = h.Session.Current.Engine.SegmentId!.Value;
        h.Guard();
        await h.RunDueAsync();
        await h.Session.KeepWorkingAsync();

        await h.RunForAsync(M(40));
        h.Idle.LastInputUtc = LocalUtc(23, 10);
        await h.RunForAsync(M(51));

        Assert.Equal(TimerState.Idle, h.Session.Current.Engine.State);
        var seg = await h.Db.Activity.GetSegmentAsync(segmentId, Ct);
        Assert.NotNull(seg);
        Assert.Equal(LocalUtc(23, 10), seg.EndUtc);
    }

    [Fact]
    public async Task guard_reevaluates_after_time_zone_change()
    {
        await using var h = await CreateAsync(LocalUtc(8));
        h.Guard();
        await h.RunDueAsync();
        Assert.Equal(0, Count(h, NotificationCategory.StartPrompt));

        // La zona pasa de UTC-3 a UTC-2: ya son las 09:00 locales.
        var minus2 = TimeZoneInfo.CreateCustomTimeZone("T-02", TimeSpan.FromHours(-2), "T-02", "T-02");
        h.TimeZone.OnRefresh = () => h.Clock.LocalZone = minus2;
        h.Events.ChangeTime();
        await h.RunDueAsync();

        Assert.True(h.TimeZone.Calls > 0);
        Assert.Equal(1, Count(h, NotificationCategory.StartPrompt));
    }

    [Fact]
    public async Task guard_dispose_cancels_checks()
    {
        await using var h = await CreateAsync(LocalUtc(8));
        var guard = h.Guard();
        await h.RunDueAsync();

        guard.Dispose();
        Assert.False(h.Events.HasSubscribers);
        await h.RunForAsync(M(120));

        Assert.Empty(h.Notifications.Shown);
    }
}
