using StandFlow.Domain;
using StandFlow.Domain.Timer;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Domain;

public class TimerEngineTransitionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeClock _clock = new(T0, TestZones.Minus3);

    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private static EngineSettings Settings(TransitionMode mode = TransitionMode.ManualConfirm) =>
        new(mode, M(1), PauseOnLock: true, IdleAutoPause: true);

    private TimerEngine Engine(TransitionMode mode = TransitionMode.ManualConfirm, RoutineDurations? durations = null) =>
        new(_clock, Settings(mode), durations ?? RoutineDurations.Moderate);

    private TimerEngine Started(TransitionMode mode = TransitionMode.ManualConfirm, RoutineDurations? durations = null,
        ActivityType initial = ActivityType.Sitting)
    {
        var e = Engine(mode, durations);
        e.StartDay(initial);
        return e;
    }

    private static IEnumerable<NotificationDue> Notifications(IReadOnlyList<EngineEffect> fx) => fx.OfType<NotificationDue>();

    [Fact]
    public void StartDay_opens_day_and_sitting_segment()
    {
        var e = Engine();
        var fx = e.StartDay(ActivityType.Sitting);

        var day = Assert.Single(fx.OfType<DayStarted>()).Day;
        Assert.Equal(new DateOnly(2026, 11, 30), day.LocalDate);
        Assert.Equal(T0, day.StartedUtc);
        var seg = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Sitting, seg.Type);
        Assert.Equal(3600, seg.PlannedSeconds);
        Assert.Equal(day.Id, seg.WorkDayId);
        Assert.Equal(T0, seg.StartUtc);
        Assert.IsType<StateChanged>(fx[^1]);
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(ActivityType.Standing, e.View.Next);
        Assert.Equal(new DateOnly(2026, 11, 30), e.View.WorkDayDate);
    }

    [Fact]
    public void StartDay_twice_is_noop()
    {
        var e = Started();
        Assert.Empty(e.StartDay(ActivityType.Standing));
    }

    [Fact]
    public void Commands_in_Idle_are_noops()
    {
        var e = Engine();
        Assert.Empty(e.Confirm());
        Assert.Empty(e.Skip());
        Assert.Empty(e.Tick());
        Assert.Empty(e.Snooze(M(5)));
        Assert.Empty(e.Extend(M(5)));
        Assert.Empty(e.SwitchTo(ActivityType.Standing));
        Assert.Empty(e.Reset());
        Assert.Empty(e.EndDay());
        Assert.Null(e.NextDeadlineUtc());
        Assert.Equal(TimerState.Idle, e.View.State);
    }

    [Fact]
    public void Tick_at_59m_emits_EarlyReminder_once()
    {
        var e = Started();
        _clock.Advance(M(59));

        var n = Assert.Single(Notifications(e.Tick()));
        Assert.Equal(NotificationKind.EarlyReminder, n.Kind);
        Assert.Equal(ActivityType.Sitting, n.Current);
        Assert.Equal(ActivityType.Standing, n.Next);
        Assert.Equal(e.View.SegmentId, n.SegmentId);

        Assert.Empty(Notifications(e.Tick()));
    }

    [Fact]
    public void Tick_at_60m_manual_enters_Awaiting()
    {
        var e = Started();
        _clock.Advance(M(60));

        var fx = e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
        var n = Assert.Single(Notifications(fx));
        Assert.Equal(NotificationKind.TransitionDue, n.Kind);
        Assert.IsType<StateChanged>(fx[^1]);

        Assert.Empty(Notifications(e.Tick()));
    }

    [Fact]
    public void Overtime_counts_as_current_activity()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        _clock.Advance(M(7));

        Assert.Equal(M(7), e.View.Overtime);
        Assert.Equal(TimeSpan.Zero, e.View.Remaining);

        var fx = e.Confirm();
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(ActivityType.Sitting, closed.Type);
        Assert.Equal(4020, closed.ActualSeconds);
        Assert.Equal(SegmentStatus.Completed, closed.Status);
        Assert.Equal(EndReason.PlannedTransition, closed.EndReason);
        Assert.Equal(T0 + M(67), closed.EndUtc);
        var started = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Standing, started.Type);
        Assert.Equal(1800, started.PlannedSeconds);
        Assert.Equal(T0 + M(67), started.StartUtc);
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Confirm_while_running_is_noop()
    {
        var e = Started();
        _clock.Advance(M(10));
        Assert.Empty(e.Confirm());
    }

    [Fact]
    public void Auto_mode_closes_at_exact_planned()
    {
        var e = Started(TransitionMode.Auto);
        _clock.Advance(M(60) + S(2));

        var fx = e.Tick();
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(3600, closed.ActualSeconds);
        Assert.Equal(SegmentStatus.Completed, closed.Status);
        Assert.Equal(EndReason.AutoTransition, closed.EndReason);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.Zero), closed.EndUtc);
        var started = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        Assert.Equal(closed.EndUtc, started.StartUtc);
        Assert.Equal(ActivityType.Standing, e.View.Current);
        Assert.Equal(S(2), e.View.Active);
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Full_cycle_order()
    {
        var e = Started(TransitionMode.Auto);
        var started = new List<ActivityType>();

        foreach (var step in new[] { M(60), M(30), M(5) })
        {
            _clock.Advance(step);
            started.AddRange(e.Tick().OfType<SegmentStarted>().Select(s => s.Segment.Type));
        }

        Assert.Equal([ActivityType.Standing, ActivityType.Movement, ActivityType.Sitting], started);
    }

    [Fact]
    public void Movement_disabled_cycle()
    {
        var durations = RoutineDurations.Moderate with { MovementEnabled = false };
        var e = Started(TransitionMode.Auto, durations, ActivityType.Standing);

        Assert.Equal(ActivityType.Sitting, e.View.Next);
        _clock.Advance(M(30));
        var started = Assert.Single(e.Tick().OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Sitting, started.Type);
    }

    [Fact]
    public void Skip_before_planned_is_Skipped()
    {
        var e = Started();
        _clock.Advance(M(10));

        var fx = e.Skip();
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.Skipped, closed.Status);
        Assert.Equal(EndReason.Skip, closed.EndReason);
        Assert.Equal(600, closed.ActualSeconds);
        Assert.Equal(ActivityType.Standing, Assert.Single(fx.OfType<SegmentStarted>()).Segment.Type);
    }

    [Fact]
    public void Skip_while_awaiting_is_Completed()
    {
        var e = Started();
        _clock.Advance(M(61));
        e.Tick();

        var closed = Assert.Single(e.Skip().OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.Completed, closed.Status);
        Assert.Equal(EndReason.Skip, closed.EndReason);
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void SwitchTo_sets_cycle()
    {
        var e = Started();
        _clock.Advance(M(10));

        var fx = e.SwitchTo(ActivityType.Standing);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.EndedEarly, closed.Status);
        Assert.Equal(EndReason.ManualSwitch, closed.EndReason);
        Assert.Equal(ActivityType.Standing, e.View.Current);
        Assert.Equal(ActivityType.Movement, e.View.Next);
    }

    [Fact]
    public void SwitchTo_under_30s_discards()
    {
        var e = Started();
        var firstId = e.View.SegmentId;
        _clock.Advance(S(20));

        var fx = e.SwitchTo(ActivityType.Movement);
        Assert.Equal(firstId, Assert.Single(fx.OfType<SegmentDiscarded>()).SegmentId);
        Assert.Empty(fx.OfType<SegmentClosed>());
        Assert.Equal(ActivityType.Movement, Assert.Single(fx.OfType<SegmentStarted>()).Segment.Type);
    }

    [Fact]
    public void Reset_restarts_same_type()
    {
        var e = Started();
        _clock.Advance(M(10));

        var fx = e.Reset();
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.EndedEarly, closed.Status);
        Assert.Equal(EndReason.Reset, closed.EndReason);
        Assert.Equal(600, closed.ActualSeconds);
        var started = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Sitting, started.Type);
        Assert.Equal(3600, started.PlannedSeconds);
        Assert.Equal(TimeSpan.Zero, e.View.Active);
    }

    [Fact]
    public void Extend_running()
    {
        var e = Started();
        _clock.Advance(M(10));

        Assert.NotEmpty(e.Extend(M(5)));
        Assert.Equal(S(3900), e.View.Planned);

        _clock.Advance(M(50));
        e.Tick();
        Assert.Equal(TimerState.Running, e.View.State);

        _clock.Advance(M(5));
        e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
    }

    [Fact]
    public void Extend_awaiting_counts_from_now()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        _clock.Advance(M(8));

        e.Extend(M(5));
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(S(4380), e.View.Planned);
    }

    [Fact]
    public void Snooze_reminds_once()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();

        Assert.NotEmpty(e.Snooze(M(5)));
        _clock.Advance(M(3));
        Assert.Empty(Notifications(e.Tick()));

        _clock.Advance(M(2));
        var n = Assert.Single(Notifications(e.Tick()));
        Assert.Equal(NotificationKind.TransitionReminder, n.Kind);

        _clock.Advance(M(5));
        Assert.Empty(Notifications(e.Tick()));
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
    }

    [Fact]
    public void Snooze_while_running_is_noop()
    {
        var e = Started();
        Assert.Empty(e.Snooze(M(5)));
    }

    [Fact]
    public void EndDay_closes_everything()
    {
        var e = Started();
        var dayId = e.View.WorkDayId;
        _clock.Advance(M(60));
        e.Tick();
        _clock.Advance(M(10));

        var fx = e.EndDay();
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.Completed, closed.Status);
        Assert.Equal(EndReason.DayEnded, closed.EndReason);
        var ended = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(EndReason.DayEnded, ended.Reason);
        Assert.Equal(dayId, ended.WorkDayId);
        Assert.Equal(T0 + M(70), ended.EndUtc);
        Assert.IsType<StateChanged>(fx[^1]);
        Assert.Equal(TimerState.Idle, e.View.State);
        Assert.Null(e.View.WorkDayId);
        Assert.Null(e.NextDeadlineUtc());
    }

    [Fact]
    public void NextDeadline_points_to_early_reminder_then_planned()
    {
        var e = Started();
        _clock.Advance(M(10));
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 12, 59, 0, TimeSpan.Zero), e.NextDeadlineUtc());

        _clock.Advance(M(49));
        e.Tick();
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 13, 0, 0, TimeSpan.Zero), e.NextDeadlineUtc());
    }

    [Fact]
    public void NextDeadline_in_awaiting_is_snooze_end()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        Assert.Null(e.NextDeadlineUtc());

        e.Snooze(M(5));
        Assert.Equal(T0 + M(65), e.NextDeadlineUtc());
    }

    [Fact]
    public void UpdateDurations_applies_next_segment()
    {
        var e = Started();
        _clock.Advance(M(10));

        e.UpdateDurations(new RoutineDurations(M(45), M(10), M(5), true));
        Assert.Equal(M(60), e.View.Planned);

        _clock.Advance(M(50));
        e.Tick();
        var started = Assert.Single(e.Confirm().OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Standing, started.Type);
        Assert.Equal(600, started.PlannedSeconds);
    }

    [Fact]
    public void Auto_transition_notification_is_tagged_with_new_segment()
    {
        var e = Started(TransitionMode.Auto);
        _clock.Advance(M(60));

        var fx = e.Tick();
        var started = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        var n = Assert.Single(Notifications(fx));
        Assert.Equal(NotificationKind.TransitionDue, n.Kind);
        Assert.Equal(started.Id, n.SegmentId);
        Assert.Equal(e.View.SegmentId, n.SegmentId);
        Assert.Equal(ActivityType.Sitting, n.Current);
        Assert.Equal(ActivityType.Standing, n.Next);
    }

    [Fact]
    public void Extend_from_awaiting_renotifies_once()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        e.Extend(M(5));

        _clock.Advance(M(5));
        var n = Assert.Single(Notifications(e.Tick()));
        Assert.Equal(NotificationKind.TransitionDue, n.Kind);
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
        Assert.Empty(Notifications(e.Tick()));
    }

    [Fact]
    public void State_change_without_other_effects_emits_StateChanged()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        e.Pause(PauseReason.Idle, _clock.UtcNow - M(2));
        e.Resume(PauseReason.Idle);
        Assert.Equal(TimerState.Running, e.View.State);

        _clock.Advance(M(2));
        var fx = e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
        Assert.IsType<StateChanged>(Assert.Single(fx));
    }
}
