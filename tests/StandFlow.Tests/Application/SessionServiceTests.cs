using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Application.Abstractions;
using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Domain.Timer;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class SessionServiceTests
{
    // Lunes 30-11-2026 09:00 en UTC-3 (dentro del horario por defecto L–V 09:00–18:00).
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Harness : IAsyncDisposable
    {
        private readonly List<SessionService> _services = [];

        private Harness(TestDb db, FakeClock clock)
        {
            Db = db;
            Clock = clock;
        }

        public TestDb Db { get; }
        public FakeClock Clock { get; }
        public FakeScheduler Scheduler { get; private set; } = null!;
        public FakeNotificationService Notifications { get; private set; } = null!;
        public FakeSoundPlayer Sound { get; private set; } = null!;
        public FlakySnapshotRepository Snapshots { get; private set; } = null!;
        public SessionService Service { get; private set; } = null!;

        public static async Task<Harness> CreateAsync(DateTimeOffset? start = null, Action<UserSettings>? configure = null)
        {
            var db = await TestDb.CreateAsync();
            if (configure is not null)
            {
                var s = await db.Settings.GetAsync(Ct);
                configure(s);
                await db.Settings.SaveAsync(s);
            }

            var h = new Harness(db, new FakeClock(start ?? T0, TestZones.Minus3));
            h.NewService();
            return h;
        }

        /// <summary>Simula reabrir la app: servicio nuevo (programador y notificador nuevos) sobre la misma BD.</summary>
        public SessionService NewService()
        {
            Scheduler = new FakeScheduler(Clock);
            Notifications = new FakeNotificationService();
            Sound = new FakeSoundPlayer();
            Snapshots = new FlakySnapshotRepository(Db.Snapshots);
            Service = new SessionService(Clock, Db.Settings, Db.Profiles, Db.Activity, Snapshots, Scheduler,
                Notifications, Sound, NullLogger<SessionService>.Instance);
            _services.Add(Service);
            return Service;
        }

        public async Task<SessionService> StartedAsync(ActivityType initial = ActivityType.Sitting)
        {
            await Service.InitializeAsync(Ct);
            await Service.StartDayAsync(initial);
            return Service;
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var s in _services) await s.DisposeAsync();
            Db.Dispose();
        }
    }

    [Fact]
    public async Task Start_persists_day_segment_and_snapshot()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Running, view.State);

        await using (var ctx = h.Db.Factory.CreateDbContext())
        {
            var day = await ctx.WorkDays.SingleAsync(Ct);
            Assert.Equal(view.WorkDayId, day.Id);
            Assert.Equal(new DateOnly(2026, 11, 30), day.LocalDate);
        }

        var seg = await h.Db.Activity.GetSegmentAsync(view.SegmentId!.Value, Ct);
        Assert.NotNull(seg);
        Assert.Equal(SegmentStatus.InProgress, seg.Status);
        Assert.Equal(ActivityType.Sitting, seg.Type);
        Assert.Equal(3600, seg.PlannedSeconds);

        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.NotNull(snap);
        Assert.False(snap.ExitedCleanly);
        Assert.Equal(T0, snap.LastCheckpointUtc);
        Assert.Contains(view.SegmentId.Value.ToString(), snap.EngineJson);
    }

    [Fact]
    public async Task Confirm_persists_closed_segment_values()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var firstId = svc.Current.Engine.SegmentId!.Value;

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);
        Assert.Equal(TimerState.AwaitingConfirmation, svc.Current.Engine.State);
        h.Clock.Advance(M(2));
        await svc.ConfirmAsync();

        var closed = await h.Db.Activity.GetSegmentAsync(firstId, Ct);
        Assert.NotNull(closed);
        Assert.Equal(ActivityType.Sitting, closed.Type);
        Assert.Equal(3720, closed.ActualSeconds);
        Assert.Equal(SegmentStatus.Completed, closed.Status);
        Assert.Equal(EndReason.PlannedTransition, closed.EndReason);
        Assert.Equal(T0 + M(62), closed.EndUtc);

        var current = await h.Db.Activity.GetSegmentAsync(svc.Current.Engine.SegmentId!.Value, Ct);
        Assert.NotNull(current);
        Assert.Equal(ActivityType.Standing, current.Type);
        Assert.Equal(SegmentStatus.InProgress, current.Status);
        Assert.Equal(TimeSpan.FromSeconds(3720), svc.Current.TodaySitting);
    }

    [Fact]
    public async Task Transition_toast_text_and_tag()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = svc.Current.Engine.SegmentId!.Value;

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);

        var toast = h.Notifications.Shown.Last();
        Assert.Equal(NotificationCategory.Transition, toast.Category);
        Assert.Equal("Es momento de trabajar de pie", toast.Title);
        Assert.Equal("Llevas 60 min sentado.", toast.Body);
        Assert.Equal($"seg-{id}", toast.Tag);
        Assert.Equal(id, toast.SegmentId);
        Assert.Equal(["Ya cambié", "Posponer 5 min", "+5 min"], toast.Buttons.Select(b => b.Label));
        Assert.Equal([NotificationAction.Confirm, NotificationAction.Snooze, NotificationAction.Extend5],
            toast.Buttons.Select(b => b.Action));
        Assert.Equal((SoundCue.Transition, 70), h.Sound.Played.Last());
    }

    [Fact]
    public async Task Toast_removed_when_segment_closes()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = svc.Current.Engine.SegmentId!.Value;

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);
        Assert.DoesNotContain($"seg-{id}", h.Notifications.Removed);

        await svc.ConfirmAsync();
        Assert.Contains($"seg-{id}", h.Notifications.Removed);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Outside_hours_suppressed(bool notifyOutside, bool expectShown)
    {
        // 20:00 local (23:00 UTC), lunes.
        await using var h = await Harness.CreateAsync(new DateTimeOffset(2026, 11, 30, 23, 0, 0, TimeSpan.Zero),
            s => s.NotifyOutsideWorkHours = notifyOutside);
        await h.StartedAsync();

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);

        Assert.Equal(TimerState.AwaitingConfirmation, h.Service.Current.Engine.State);
        Assert.Equal(expectShown, h.Notifications.Shown.Any(n => n.Category == NotificationCategory.Transition));
        Assert.Equal(expectShown, h.Sound.Played.Count > 0);
    }

    [Fact]
    public async Task Paused_state_suppresses_notifications()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(30));
        await svc.PauseAsync();
        await h.Scheduler.RunForAsync(M(60));

        Assert.Empty(h.Notifications.Shown);
        Assert.Equal(TimerState.Paused, svc.Current.Engine.State);
    }

    [Fact]
    public async Task Goal_notified_once_per_day()
    {
        await using var h = await Harness.CreateAsync(configure: s =>
        {
            s.ActiveProfileId = Seed.CustomId;
            s.TransitionMode = TransitionMode.Auto;
        });
        var custom = (await h.Db.Profiles.GetAsync(Seed.CustomId, Ct))!;
        custom.SittingMinutes = 60;
        custom.StandingMinutes = 60;
        custom.MovementMinutes = 5;
        custom.MovementEnabled = true;
        await h.Db.Profiles.UpdateAsync(custom, Ct);

        var svc = await h.StartedAsync();
        // Sentado 60 · De pie 60 · Mov 5 · Sentado 60 · De pie 60 = 245 min → 120 min de pie.
        await h.Scheduler.RunForAsync(M(244));
        Assert.DoesNotContain(h.Notifications.Shown, n => n.Category == NotificationCategory.Goal);

        await h.Scheduler.RunForAsync(M(60));
        var goals = h.Notifications.Shown.Where(n => n.Category == NotificationCategory.Goal).ToList();
        Assert.Single(goals);
        Assert.Equal("¡Has alcanzado tu objetivo diario!", goals[0].Title);
        Assert.Equal("120 min de pie hoy.", goals[0].Body);
        Assert.True(svc.Current.TodayStanding >= M(120));

        await svc.EndDayAsync();
        // Martes 01-12 a las 09:00 local.
        h.Clock.Advance(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) - h.Clock.UtcNow);
        await svc.StartDayAsync(ActivityType.Sitting);
        await h.Scheduler.RunForAsync(M(300));

        Assert.Equal(2, h.Notifications.Shown.Count(n => n.Category == NotificationCategory.Goal));
    }

    [Fact]
    public async Task Stale_activation_ignored()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var oldId = svc.Current.Engine.SegmentId!.Value;

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);
        await svc.ConfirmAsync();

        // El segmento de pie llega a su fin y espera confirmación.
        await h.Scheduler.RunForAsync(M(31));
        var before = svc.Current.Engine;
        Assert.Equal(TimerState.AwaitingConfirmation, before.State);
        Assert.Equal(ActivityType.Standing, before.Current);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, oldId));
        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Extend5, oldId));

        var after = svc.Current.Engine;
        Assert.Equal(TimerState.AwaitingConfirmation, after.State);
        Assert.Equal(before.SegmentId, after.SegmentId);
        Assert.Equal(before.Planned, after.Planned);

        // Con el id vigente sí actúa.
        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, before.SegmentId));
        Assert.Equal(ActivityType.Movement, svc.Current.Engine.Current);
    }

    /// <summary>Sentado 60 min cumplidos: espera confirmación con su toast mostrado. Devuelve el id del segmento.</summary>
    private static async Task<Guid> AwaitingTransitionAsync(Harness h, SessionService svc)
    {
        var id = svc.Current.Engine.SegmentId!.Value;
        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);
        Assert.Equal(TimerState.AwaitingConfirmation, svc.Current.Engine.State);
        return id;
    }

    [Theory]
    [InlineData(PauseReason.Idle)]
    [InlineData(PauseReason.Lock)]
    public async Task Toast_confirm_while_auto_paused_resumes_and_transitions(PauseReason reason)
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = await AwaitingTransitionAsync(h, svc);
        await svc.AutoPauseAsync(reason);
        Assert.Equal(TimerState.Paused, svc.Current.Engine.State);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, id));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Running, view.State);
        Assert.Equal(ActivityType.Standing, view.Current);
        var closed = await h.Db.Activity.GetSegmentAsync(id, Ct);
        Assert.Equal(EndReason.PlannedTransition, closed!.EndReason);
        Assert.Contains(closed.Pauses, p => p.Reason == reason);
    }

    [Theory]
    [InlineData(PauseReason.Idle)]
    [InlineData(PauseReason.Lock)]
    public async Task Toast_extend_while_auto_paused_resumes_and_extends(PauseReason reason)
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = await AwaitingTransitionAsync(h, svc);
        await svc.AutoPauseAsync(reason);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Extend5, id));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Running, view.State);
        Assert.Equal(id, view.SegmentId);
        Assert.Equal(M(65), view.Planned);
    }

    [Fact]
    public async Task Toast_snooze_while_idle_paused_resumes_and_snoozes()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = await AwaitingTransitionAsync(h, svc);
        await svc.AutoPauseAsync(PauseReason.Idle);
        var shown = h.Notifications.Shown.Count;

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Snooze, id));

        Assert.Equal(TimerState.AwaitingConfirmation, svc.Current.Engine.State);
        await h.Scheduler.RunForAsync(M(5) + TimeSpan.FromSeconds(1));
        Assert.Equal(shown + 1, h.Notifications.Shown.Count);
        Assert.Equal(TimerState.AwaitingConfirmation, svc.Current.Engine.State);
    }

    [Fact]
    public async Task Toast_confirm_after_idle_discount_dropped_below_planned_still_transitions()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = await AwaitingTransitionAsync(h, svc);

        // Ausente 5 min: la pausa por inactividad se fecha desde el último input y descuenta 5 min del activo (59 < 60).
        h.Clock.Advance(M(4));
        await svc.AutoPauseAsync(PauseReason.Idle, h.Clock.UtcNow - M(5));
        Assert.Equal(M(59), svc.Current.Engine.Active);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, id));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Running, view.State);
        Assert.Equal(ActivityType.Standing, view.Current);
    }

    [Fact]
    public async Task Toast_actions_while_manually_paused_are_ignored()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var id = await AwaitingTransitionAsync(h, svc);
        await svc.PauseAsync();

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, id));
        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Extend5, id));
        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Snooze, id));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Paused, view.State);
        Assert.Equal(PauseReason.Manual, view.PauseReason);
        Assert.Equal(ActivityType.Sitting, view.Current);
    }

    [Fact]
    public async Task Stale_toast_does_not_resume_an_auto_pause()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var oldId = await AwaitingTransitionAsync(h, svc);
        await svc.ConfirmAsync();
        await svc.AutoPauseAsync(PauseReason.Lock);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Confirm, oldId));
        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.Extend5, oldId));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Paused, view.State);
        Assert.Equal(PauseReason.Lock, view.PauseReason);
        Assert.Equal(ActivityType.Standing, view.Current);
    }

    [Fact]
    public async Task Concurrent_commands_serialized()
    {
        await using var h = await Harness.CreateAsync();
        var svc = h.Service;
        await svc.InitializeAsync(Ct);

        await Task.WhenAll(
            Task.Run(() => svc.StartDayAsync(ActivityType.Sitting), Ct),
            Task.Run(() => svc.StartDayAsync(ActivityType.Sitting), Ct));

        await using var ctx = h.Db.Factory.CreateDbContext();
        Assert.Equal(1, await ctx.WorkDays.CountAsync(Ct));
        Assert.Equal(1, await ctx.Segments.CountAsync(Ct));
    }

    [Fact]
    public async Task CheckpointAsync_persists_snapshot_immediately()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();

        h.Clock.Advance(TimeSpan.FromSeconds(20));
        await svc.CheckpointAsync();

        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.Equal(T0 + TimeSpan.FromSeconds(20), snap!.LastCheckpointUtc);
        Assert.False(snap.ExitedCleanly);
        var seg = await h.Db.Activity.GetSegmentAsync(svc.Current.Engine.SegmentId!.Value, Ct);
        Assert.Equal(20, seg!.ActualSeconds);
    }

    [Fact]
    public async Task Activation_before_initialize_is_applied_after_it()
    {
        await using var h = await Harness.CreateAsync();

        // Arranque en frío: el toast "Comenzar" llega antes de que termine InitializeAsync.
        h.Notifications.Activate(new NotificationActivation(NotificationAction.StartDay, null));
        await h.Service.InitializeAsync(Ct);

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (h.Service.Current.Engine.State == TimerState.Idle && DateTime.UtcNow < deadline)
            await Task.Delay(10, Ct);

        Assert.Equal(TimerState.Running, h.Service.Current.Engine.State);
        Assert.Equal(ActivityType.Sitting, h.Service.Current.Engine.Current);
    }

    [Fact]
    public async Task CheckpointAsync_before_initialize_does_nothing()
    {
        await using var h = await Harness.CreateAsync();

        await h.Service.CheckpointAsync();

        Assert.Null(await h.Db.Snapshots.LoadAsync(Ct));
    }

    [Fact]
    public async Task Checkpoint_scheduled_within_60s()
    {
        await using var h = await Harness.CreateAsync();
        await h.StartedAsync();

        Assert.NotNull(h.Scheduler.LastDue);
        Assert.True(h.Scheduler.LastDue <= TimeSpan.FromSeconds(60));

        await h.Scheduler.RunForAsync(M(5));
        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.Equal(T0 + M(5), snap!.LastCheckpointUtc);
        var seg = await h.Db.Activity.GetSegmentAsync(h.Service.Current.Engine.SegmentId!.Value, Ct);
        Assert.Equal(300, seg!.ActualSeconds);
    }

    [Fact]
    public async Task Changed_raised_after_commands()
    {
        await using var h = await Harness.CreateAsync();
        await h.Service.InitializeAsync(Ct);
        var count = 0;
        h.Service.Changed += (_, _) => count++;

        await h.Service.StartDayAsync(ActivityType.Sitting);
        await h.Service.PauseAsync();

        Assert.Equal(2, count);
        Assert.Equal(TimerState.Paused, h.Service.Current.Engine.State);
    }

    [Fact]
    public async Task Initialize_restores_after_clean_exit()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var segId = svc.Current.Engine.SegmentId!.Value;
        await h.Scheduler.RunForAsync(M(10));
        await svc.ExitAsync();

        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.True(snap!.ExitedCleanly);
        Assert.Equal(T0 + M(10), snap.ExitedAtUtc);

        var svc2 = h.NewService();
        h.Clock.Advance(M(30));
        await svc2.InitializeAsync(Ct);

        Assert.Equal(TimerState.Running, svc2.Current.Engine.State);
        Assert.Equal(segId, svc2.Current.Engine.SegmentId);
        Assert.Equal(M(10), svc2.Current.Engine.Active);
        Assert.Equal(RecoveryOutcome.Resumed, svc2.Current.LastRecovery);
        Assert.Null(svc2.LastRecoveryAtUtc);

        var seg = await h.Db.Activity.GetSegmentAsync(segId, Ct);
        var pause = Assert.Single(seg!.Pauses);
        Assert.Equal(PauseReason.AppClosed, pause.Reason);
        Assert.Equal(M(30), pause.EndUtc - pause.StartUtc);
        Assert.Equal(1800, seg.PausedSeconds);
        Assert.Equal(M(10), svc2.Current.TodaySitting);
    }

    [Fact]
    public async Task Exit_while_manually_paused_still_saves_clean_snapshot()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(5));
        await svc.PauseAsync();
        await h.Scheduler.RunForAsync(M(5));
        await svc.ExitAsync();

        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.True(snap!.ExitedCleanly);
        Assert.Equal(T0 + M(10), snap.ExitedAtUtc);
    }

    [Fact]
    public async Task Initialize_crash_over_15m_reports_outcome()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var segId = svc.Current.Engine.SegmentId!.Value;
        await h.Scheduler.RunForAsync(M(5));

        // Cierre inesperado: sin Exit; se reabre 20 min después del último checkpoint.
        h.Clock.Advance(M(20));
        var svc2 = h.NewService();
        await svc2.InitializeAsync(Ct);

        Assert.Equal(RecoveryOutcome.ClosedAfterCrash, svc2.Current.LastRecovery);
        Assert.Equal(T0 + M(5), svc2.LastRecoveryAtUtc);
        Assert.Equal(TimerState.Idle, svc2.Current.Engine.State);
        var seg = await h.Db.Activity.GetSegmentAsync(segId, Ct);
        Assert.Equal(EndReason.RecoveredAfterCrash, seg!.EndReason);
        Assert.Equal(300, seg.ActualSeconds);
    }

    [Fact]
    public async Task Current_carries_monotonic_stamp_and_increasing_sequence()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var first = svc.Current;
        Assert.Equal(h.Clock.MonotonicTimestamp, first.ComputedAtTimestamp);

        h.Clock.Advance(M(2));
        await svc.PauseAsync();
        var second = svc.Current;

        Assert.Equal(h.Clock.MonotonicTimestamp, second.ComputedAtTimestamp);
        Assert.True(second.Sequence > first.Sequence);
        Assert.Equal(M(2), second.Engine.Active);

        // Republicar solo la bandera de fin de jornada no re-sella la vista (el activo sigue siendo el de entonces).
        h.Clock.Advance(M(1));
        svc.EndPromptShown = true;
        var third = svc.Current;
        Assert.True(third.Sequence > second.Sequence);
        Assert.Equal(second.ComputedAtTimestamp, third.ComputedAtTimestamp);
    }

    [Fact]
    public async Task Initialize_without_snapshot_is_idle()
    {
        await using var h = await Harness.CreateAsync();
        await h.Service.InitializeAsync(Ct);

        Assert.Equal(TimerState.Idle, h.Service.Current.Engine.State);
        Assert.Null(h.Service.Current.LastRecovery);
        Assert.Null(h.Service.LastRecoveryAtUtc);
        Assert.Equal(RoutineDurations.Moderate, h.Service.Durations);
        Assert.Equal(M(120), h.Service.Current.StandingGoal);
    }

    [Fact]
    public async Task Snapshot_carries_movement_goal_and_follows_settings()
    {
        await using var h = await Harness.CreateAsync(configure: s => s.DailyMovementGoalMinutes = 30);
        await h.Service.InitializeAsync(Ct);
        Assert.Equal(M(30), h.Service.Current.MovementGoal);

        var settings = await h.Db.Settings.GetAsync(Ct);
        settings.DailyMovementGoalMinutes = 45;
        await h.Service.ApplySettingsAsync(settings, RoutineDurations.Moderate);
        Assert.Equal(M(45), h.Service.Current.MovementGoal);

        settings.DailyMovementGoalMinutes = 0;
        await h.Service.ApplySettingsAsync(settings, RoutineDurations.Moderate);
        Assert.Equal(TimeSpan.Zero, h.Service.Current.MovementGoal);
    }

    [Fact]
    public async Task Profile_change_mid_segment_keeps_plan()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(10));

        var settings = await h.Db.Settings.GetAsync(Ct);
        settings.ActiveProfileId = Seed.BeginnerId;
        var beginner = (await h.Db.Profiles.GetAsync(Seed.BeginnerId, Ct))!;
        await svc.ApplySettingsAsync(settings, beginner.ToDurations());

        Assert.Equal(M(60), svc.Current.Engine.Planned);

        await svc.SkipAsync();
        Assert.Equal(ActivityType.Standing, svc.Current.Engine.Current);
        Assert.Equal(M(10), svc.Current.Engine.Planned);
    }

    [Fact]
    public async Task AutoEnd_skipped_while_suspended()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(10));
        await svc.AutoPauseAsync(PauseReason.Suspend);

        await svc.AutoEndAsync(h.Clock.UtcNow);
        Assert.Equal(TimerState.Paused, svc.Current.Engine.State);

        await svc.AutoResumeAsync(PauseReason.Suspend);
        await svc.AutoEndAsync(h.Clock.UtcNow);
        Assert.Equal(TimerState.Idle, svc.Current.Engine.State);
    }

    [Fact]
    public async Task Suspend_without_resume_event_is_resolved_by_the_checkpoint_timer()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var segId = svc.Current.Engine.SegmentId!.Value;
        await h.Scheduler.RunForAsync(M(10));
        await svc.AutoPauseAsync(PauseReason.Suspend);

        // Nunca llega Resumed, pero el timer de checkpoint sigue corriendo: la máquina está despierta.
        await h.Scheduler.RunForAsync(M(1));
        Assert.Equal(TimerState.Paused, svc.Current.Engine.State);
        await h.Scheduler.RunForAsync(M(2));

        var view = svc.Current.Engine;
        Assert.Equal(TimerState.Running, view.State);
        Assert.Equal(segId, view.SegmentId);
        var seg = await h.Db.Activity.GetSegmentAsync(segId, Ct);
        var pause = Assert.Single(seg!.Pauses);
        Assert.Equal(PauseReason.Suspend, pause.Reason);
        Assert.Equal(TimeSpan.FromSeconds(120), pause.EndUtc - pause.StartUtc);
    }

    [Fact]
    public async Task Overnight_suspend_without_resume_event_closes_the_day_at_suspend_time()
    {
        // 23:00 locales del 30-11 (UTC-3): se suspende a las 23:30 y el equipo despierta a las 08:30 del 01-12.
        await using var h = await Harness.CreateAsync(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero));
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(30));
        await svc.AutoPauseAsync(PauseReason.Suspend);
        var suspendedAt = h.Clock.UtcNow;

        h.Clock.Sleep(TimeSpan.FromHours(9), monotonicIncludesSleep: false);
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);

        Assert.Equal(TimerState.Idle, svc.Current.Engine.State);
        await using var ctx = h.Db.Factory.CreateDbContext();
        var day = await ctx.WorkDays.SingleAsync(Ct);
        Assert.Equal(suspendedAt, day.EndedUtc);
        Assert.Null(h.Scheduler.NextDueUtc);
    }

    [Fact]
    public async Task Keep_working_and_end_prompt_flags()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();

        svc.EndPromptShown = true;
        Assert.True(svc.Current.EndPromptActive);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.KeepWorking, null));
        Assert.True(svc.KeepWorkingChosen);
        Assert.False(svc.Current.EndPromptActive);
        Assert.Contains(NotificationComposer.EndPromptTag, h.Notifications.Removed);

        await svc.HandleActivationAsync(new NotificationActivation(NotificationAction.EndDay, null));
        Assert.Equal(TimerState.Idle, svc.Current.Engine.State);
        Assert.False(svc.KeepWorkingChosen);
        Assert.False(svc.EndPromptShown);
    }

    [Fact]
    public async Task Auto_mode_transition_toast_offers_only_extend()
    {
        await using var h = await Harness.CreateAsync(configure: s => s.TransitionMode = TransitionMode.Auto);
        await h.StartedAsync();

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);

        Assert.Equal(ActivityType.Standing, h.Service.Current.Engine.Current);
        var toast = h.Notifications.Shown.Last(n => n.Category == NotificationCategory.Transition);
        Assert.Equal("Es momento de trabajar de pie", toast.Title);
        Assert.Equal(h.Service.Current.Engine.SegmentId, toast.SegmentId);
        var button = Assert.Single(toast.Buttons);
        Assert.Equal(("+5 min", NotificationAction.Extend5), (button.Label, button.Action));
    }

    [Fact]
    public async Task Notifications_delivered_after_releasing_gate()
    {
        await using var h = await Harness.CreateAsync();
        var busyDuringCalls = new List<bool>();
        h.Notifications.OnCall = () => busyDuringCalls.Add(h.Service.IsBusy);
        var svc = await h.StartedAsync();
        var id = svc.Current.Engine.SegmentId!.Value;

        h.Clock.Advance(M(60));
        await h.Scheduler.RunDueAsync(h.Clock.UtcNow);
        await svc.ConfirmAsync();

        Assert.NotEmpty(h.Notifications.Shown);
        Assert.Contains($"seg-{id}", h.Notifications.Removed);
        Assert.NotEmpty(busyDuringCalls);
        Assert.All(busyDuringCalls, Assert.False);
    }

    [Fact]
    public async Task Start_prompt_removed_when_day_starts()
    {
        await using var h = await Harness.CreateAsync();
        await h.StartedAsync();

        Assert.Contains(NotificationComposer.StartPromptTag, h.Notifications.Removed);
    }

    [Fact]
    public async Task Changed_raised_even_when_persistence_fails()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        var changed = 0;
        svc.Changed += (_, _) => changed++;

        h.Snapshots.FailSaves = true;
        await Assert.ThrowsAsync<IOException>(svc.PauseAsync);

        Assert.Equal(1, changed);
        Assert.Equal(TimerState.Paused, svc.Current.Engine.State);
        Assert.NotNull(h.Scheduler.NextDueUtc);
    }

    [Fact]
    public async Task Initialize_failure_still_schedules_checkpoint()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync();
        await h.Scheduler.RunForAsync(M(5));
        await svc.ExitAsync();

        h.NewService();
        h.Clock.Advance(M(1));
        h.Snapshots.FailSaves = true;
        await Assert.ThrowsAsync<IOException>(() => h.Service.InitializeAsync(Ct));

        Assert.Equal(TimerState.Running, h.Service.Current.Engine.State);
        Assert.NotNull(h.Scheduler.NextDueUtc);

        // El ciclo de checkpoints sigue y se recupera cuando el guardado vuelve a funcionar.
        h.Snapshots.FailSaves = false;
        await h.Scheduler.RunForAsync(M(2));
        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.False(snap!.ExitedCleanly);
        Assert.Equal(h.Clock.UtcNow, snap.LastCheckpointUtc);
    }

    [Fact]
    public async Task Goal_date_saved_when_settings_lower_goal()
    {
        await using var h = await Harness.CreateAsync();
        var svc = await h.StartedAsync(ActivityType.Standing);
        // Último checkpoint a los 10 min; los ajustes llegan a los 10,5 min, entre checkpoints.
        await h.Scheduler.RunForAsync(M(10.5));
        Assert.DoesNotContain(h.Notifications.Shown, n => n.Category == NotificationCategory.Goal);

        var settings = await h.Db.Settings.GetAsync(Ct);
        settings.DailyStandingGoalMinutes = 5;
        await svc.ApplySettingsAsync(settings, RoutineDurations.Moderate);

        Assert.Single(h.Notifications.Shown, n => n.Category == NotificationCategory.Goal);
        var snap = await h.Db.Snapshots.LoadAsync(Ct);
        Assert.Contains("\"GoalNotifiedDate\":\"2026-11-30\"", snap!.EngineJson);
        Assert.Equal(T0 + M(10.5), snap.LastCheckpointUtc);
    }

    [Fact]
    public async Task Notification_activation_event_dispatches_to_engine()
    {
        await using var h = await Harness.CreateAsync();
        await h.Service.InitializeAsync(Ct);
        var changed = new TaskCompletionSource();
        h.Service.Changed += (_, _) => changed.TrySetResult();

        h.Notifications.Activate(new NotificationActivation(NotificationAction.StartDay, null));
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.Equal(TimerState.Running, h.Service.Current.Engine.State);
        Assert.Equal(ActivityType.Sitting, h.Service.Current.Engine.Current);
    }
}
