using StandFlow.Domain;
using StandFlow.Domain.Timer;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Domain;

public class TimerEnginePauseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeClock _clock = new(T0, TestZones.Minus3);

    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    private TimerEngine Started(bool pauseOnLock = true, bool idleAutoPause = true,
        TransitionMode mode = TransitionMode.ManualConfirm)
    {
        var e = new TimerEngine(_clock, new EngineSettings(mode, M(1), pauseOnLock, idleAutoPause),
            RoutineDurations.Moderate);
        e.StartDay(ActivityType.Sitting);
        return e;
    }

    [Fact]
    public void Manual_pause_excludes_time()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(20));

        var fx = e.Resume();
        var closed = Assert.Single(fx.OfType<PauseClosed>());
        Assert.Equal(PauseReason.Manual, closed.Pause.Reason);
        Assert.Equal(M(20), closed.Pause.EndUtc - closed.Pause.StartUtc);
        Assert.Equal(e.View.SegmentId, closed.SegmentId);
        Assert.Equal(M(10), e.View.Active);

        _clock.Advance(M(50));
        e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
    }

    [Fact]
    public void Auto_resume_cannot_clear_manual()
    {
        var e = Started();
        e.Pause(PauseReason.Manual);

        Assert.Empty(e.Resume(PauseReason.Lock));
        Assert.Equal(TimerState.Paused, e.View.State);
    }

    [Fact]
    public void Lock_pauses_and_unlock_resumes()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Lock);
        Assert.Equal(TimerState.Paused, e.View.State);
        Assert.Equal(PauseReason.Lock, e.View.PauseReason);
        _clock.Advance(M(5));

        Assert.NotEmpty(e.Resume(PauseReason.Lock));
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(M(10), e.View.Active);
        Assert.Null(e.View.PauseReason);
    }

    [Fact]
    public void Lock_ignored_when_option_off()
    {
        var e = Started(pauseOnLock: false);
        Assert.Empty(e.Pause(PauseReason.Lock));
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Idle_ignored_when_option_off()
    {
        var e = Started(idleAutoPause: false);
        _clock.Advance(M(10));
        Assert.Empty(e.Pause(PauseReason.Idle, _clock.UtcNow - M(5)));
        Assert.Equal(M(10), e.View.Active);
    }

    [Fact]
    public void Idle_is_retroactive()
    {
        var e = Started();
        _clock.Advance(M(20));

        e.Pause(PauseReason.Idle, _clock.UtcNow - M(5));
        Assert.Equal(M(15), e.View.Active);

        _clock.Advance(M(3));
        var closed = Assert.Single(e.Resume(PauseReason.Idle).OfType<PauseClosed>()).Pause;
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 12, 15, 0, TimeSpan.Zero), closed.StartUtc);
        Assert.Equal(M(8), closed.EndUtc - closed.StartUtc);
        Assert.Equal(M(15), e.View.Active);
    }

    [Fact]
    public void Idle_retroactive_is_clamped_to_active()
    {
        var e = Started();
        _clock.Advance(M(2));

        e.Pause(PauseReason.Idle, _clock.UtcNow - M(30));
        Assert.Equal(TimeSpan.Zero, e.View.Active);
    }

    [Fact]
    public void Idle_retroactive_never_reaches_before_last_resume()
    {
        var e = Started();
        _clock.Advance(M(10));
        var lockStart = _clock.UtcNow;
        e.Pause(PauseReason.Lock);
        _clock.Advance(M(30));
        e.Resume(PauseReason.Lock);
        _clock.Advance(M(1));

        e.Pause(PauseReason.Idle, lockStart);
        Assert.Equal(M(10), e.View.Active);

        _clock.Advance(M(2));
        var idle = Assert.Single(e.Resume(PauseReason.Idle).OfType<PauseClosed>()).Pause;
        Assert.Equal(T0 + M(40), idle.StartUtc);
        Assert.Equal(M(3), idle.EndUtc - idle.StartUtc);

        var closed = Assert.Single(e.SwitchTo(ActivityType.Standing).OfType<SegmentClosed>()).Segment;
        Assert.Equal(600, closed.ActualSeconds);
        Assert.Equal(33 * 60, closed.PausedSeconds);
        Assert.Equal(T0 + M(43), closed.EndUtc);
    }

    [Fact]
    public void Undetected_sleep_before_confirm_is_recorded_as_suspend()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: false);

        var fx = e.Confirm();
        var pause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Suspend, pause.Reason);
        Assert.Equal(TimeSpan.FromHours(2), pause.EndUtc - pause.StartUtc);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(3600, closed.ActualSeconds);
        Assert.Equal(7200, closed.PausedSeconds);
        Assert.Equal(T0 + M(60) + TimeSpan.FromHours(2), closed.EndUtc);
        Assert.Equal(closed.EndUtc, Assert.Single(fx.OfType<SegmentStarted>()).Segment.StartUtc);
    }

    [Fact]
    public void Undetected_sleep_before_idle_pause_is_suspend_not_idle()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Tick();
        var lastInput = _clock.UtcNow;
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: false);

        var fx = e.Pause(PauseReason.Idle, lastInput);
        var suspend = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Suspend, suspend.Reason);
        Assert.Equal(TimeSpan.FromHours(2), suspend.EndUtc - suspend.StartUtc);
        Assert.Equal(M(10), e.View.Active);
        Assert.Equal(PauseReason.Idle, e.View.PauseReason);

        _clock.Advance(M(1));
        var idle = Assert.Single(e.Resume(PauseReason.Idle).OfType<PauseClosed>()).Pause;
        Assert.Equal(suspend.EndUtc, idle.StartUtc);
        Assert.Equal(M(1), idle.EndUtc - idle.StartUtc);
        Assert.Equal(M(10), e.View.Active);
    }

    [Fact]
    public void Movement_ignores_idle_and_lock_but_not_suspend()
    {
        var e = Started();
        _clock.Advance(M(1));
        e.SwitchTo(ActivityType.Movement);

        Assert.Empty(e.Pause(PauseReason.Idle, _clock.UtcNow));
        Assert.Empty(e.Pause(PauseReason.Lock));
        Assert.NotEmpty(e.Pause(PauseReason.Suspend));
        Assert.Equal(TimerState.Paused, e.View.State);
    }

    [Fact]
    public void Pause_in_awaiting_returns_to_awaiting()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();

        e.Pause(PauseReason.Idle, _clock.UtcNow);
        Assert.Equal(TimerState.Paused, e.View.State);
        e.Resume(PauseReason.Idle);
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
    }

    [Fact]
    public void Suspend_with_event()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Suspend);
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: false);

        var closed = Assert.Single(e.Resume(PauseReason.Suspend).OfType<PauseClosed>()).Pause;
        Assert.Equal(M(10), e.View.Active);
        Assert.Equal(PauseReason.Suspend, closed.Reason);
        Assert.Equal(TimeSpan.FromHours(2), closed.EndUtc - closed.StartUtc);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tick_after_long_suspend_without_resume_event_resumes(bool monotonicIncludesSleep)
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Suspend);
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep);

        // Que el timer corra prueba que la máquina está despierta aunque Windows no avisó el despertar.
        var fx = e.Tick();

        var closed = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Suspend, closed.Reason);
        Assert.Equal(TimeSpan.FromHours(2), closed.EndUtc - closed.StartUtc);
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(M(10), e.View.Active);
    }

    [Fact]
    public void Tick_resumes_suspend_pause_only_after_the_grace_period()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Suspend);

        // Aún pudo ser el instante previo a dormirse: no se reanuda.
        _clock.Advance(S(60));
        Assert.Empty(e.Tick().OfType<PauseClosed>());
        _clock.Advance(S(59));
        Assert.Empty(e.Tick().OfType<PauseClosed>());
        Assert.Equal(TimerState.Paused, e.View.State);
        Assert.Equal(PauseReason.Suspend, e.View.PauseReason);

        _clock.Advance(S(1));
        Assert.Equal(TimerEngine.SuspendResumeGrace, S(120));
        Assert.Single(e.Tick().OfType<PauseClosed>());
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Tick_does_not_resume_other_pauses()
    {
        foreach (var reason in new[] { PauseReason.Manual, PauseReason.Idle, PauseReason.Lock })
        {
            var e = Started();
            _clock.Advance(M(10));
            e.Pause(reason, reason == PauseReason.Idle ? _clock.UtcNow : null);

            _clock.Advance(TimeSpan.FromHours(3));
            Assert.Empty(e.Tick().OfType<PauseClosed>());
            Assert.Equal(TimerState.Paused, e.View.State);
            Assert.Equal(reason, e.View.PauseReason);
        }
    }

    [Fact]
    public void Tick_after_suspend_from_awaiting_resumes_to_awaiting()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        e.Pause(PauseReason.Suspend);
        _clock.Sleep(TimeSpan.FromHours(1), monotonicIncludesSleep: false);

        e.Tick();

        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
    }

    [Fact]
    public void Tick_after_overnight_suspend_without_resume_event_autoends_at_suspend()
    {
        // 23:00 locales del 30-11; se suspende a las 23:30 y se despierta a las 08:30 del 01-12.
        _clock.Advance(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero) - _clock.UtcNow);
        var e = Started();
        _clock.Advance(M(30));
        e.Pause(PauseReason.Suspend);
        _clock.Sleep(TimeSpan.FromHours(9), monotonicIncludesSleep: false);

        var fx = e.Tick();

        var dayEnded = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 2, 30, 0, TimeSpan.Zero), dayEnded.EndUtc);
        Assert.Equal(EndReason.DayAutoEnded, dayEnded.Reason);
        Assert.Equal(1800, Assert.Single(fx.OfType<SegmentClosed>()).Segment.ActualSeconds);
        Assert.Equal(TimerState.Idle, e.View.State);
    }

    [Fact]
    public void Sleep_without_event_monotonic_included()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Tick();
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: true);

        var fx = e.Tick();
        Assert.Equal(M(10), e.View.Active);
        var closed = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Suspend, closed.Reason);
        Assert.InRange(closed.EndUtc!.Value - closed.StartUtc, TimeSpan.FromHours(2) - S(60), TimeSpan.FromHours(2) + S(60));
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Sleep_without_event_monotonic_excluded()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Tick();
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: false);

        var fx = e.Tick();
        Assert.Equal(M(10), e.View.Active);
        var closed = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Suspend, closed.Reason);
        Assert.Equal(TimeSpan.FromHours(2), closed.EndUtc - closed.StartUtc);
    }

    [Fact]
    public void Undetected_sleep_pause_is_part_of_closed_segment()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Tick();
        _clock.Sleep(TimeSpan.FromHours(2), monotonicIncludesSleep: false);
        e.Tick();
        _clock.Advance(M(5));

        var closed = Assert.Single(e.SwitchTo(ActivityType.Standing).OfType<SegmentClosed>()).Segment;
        Assert.Equal(900, closed.ActualSeconds);
        Assert.Equal(7200, closed.PausedSeconds);
        Assert.Equal(T0 + M(15) + TimeSpan.FromHours(2), closed.EndUtc);
        Assert.Single(closed.Pauses);
    }

    [Fact]
    public void Clock_change_disables_wall_gap_detection()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Tick();
        _clock.JumpWall(TimeSpan.FromHours(1));
        e.NotifyClockChanged();
        _clock.Advance(M(1));

        Assert.Empty(e.Tick().OfType<PauseClosed>());
        Assert.Equal(M(11), e.View.Active);
    }

    [Fact]
    public void Wall_jump_forward_does_not_change_duration()
    {
        var e = Started();
        _clock.Advance(M(10));
        _clock.JumpWall(TimeSpan.FromHours(1));
        e.NotifyClockChanged();
        _clock.Advance(M(10));

        var closed = Assert.Single(e.SwitchTo(ActivityType.Standing).OfType<SegmentClosed>()).Segment;
        Assert.Equal(1200, closed.ActualSeconds);
        Assert.Equal(closed.StartUtc + M(20), closed.EndUtc);
    }

    [Fact]
    public void Wall_jump_backward_does_not_change_duration()
    {
        var e = Started();
        _clock.Advance(M(10));
        _clock.JumpWall(TimeSpan.FromHours(-1));
        e.NotifyClockChanged();
        _clock.Advance(M(10));

        var closed = Assert.Single(e.SwitchTo(ActivityType.Standing).OfType<SegmentClosed>()).Segment;
        Assert.Equal(1200, closed.ActualSeconds);
        Assert.Equal(closed.StartUtc + M(20), closed.EndUtc);
    }

    [Fact]
    public void Dst_or_zone_change_keeps_workday_date()
    {
        var e = Started();
        Assert.Equal(T0, e.View.SegmentStartUtc);
        _clock.JumpWall(TimeSpan.FromHours(1));
        e.NotifyClockChanged();
        _clock.Advance(TimeSpan.FromHours(2));

        Assert.Equal(new DateOnly(2026, 11, 30), e.View.WorkDayDate);
        var fx = e.EndDay();
        Assert.Equal(7200, fx.OfType<SegmentClosed>().Sum(s => s.Segment.ActualSeconds));
    }

    [Fact]
    public void Snooze_survives_wall_jump_backward()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        e.Snooze(M(5));
        _clock.JumpWall(TimeSpan.FromHours(-1));
        e.NotifyClockChanged();

        Assert.Equal(_clock.UtcNow + M(5), e.NextDeadlineUtc());
        _clock.Advance(M(5));
        var n = Assert.Single(e.Tick().OfType<NotificationDue>());
        Assert.Equal(NotificationKind.TransitionReminder, n.Kind);
    }

    [Fact]
    public void Snooze_survives_wall_jump_forward()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        e.Snooze(M(5));
        _clock.JumpWall(TimeSpan.FromHours(1));
        e.NotifyClockChanged();

        _clock.Advance(M(1));
        Assert.Empty(e.Tick().OfType<NotificationDue>());
        _clock.Advance(M(4));
        Assert.Single(e.Tick().OfType<NotificationDue>());
    }

    [Fact]
    public void NotifyClockChanged_in_idle_is_noop()
    {
        var e = new TimerEngine(_clock, new EngineSettings(TransitionMode.ManualConfirm, M(1), true, true),
            RoutineDurations.Moderate);
        Assert.Empty(e.NotifyClockChanged());
        Assert.Empty(e.Pause(PauseReason.Manual));
        Assert.Empty(e.Resume());
    }

    [Fact]
    public void Pause_returns_StateChanged_even_without_other_effects()
    {
        var e = Started();
        _clock.Advance(M(10));

        var fx = e.Pause(PauseReason.Manual);
        Assert.IsType<StateChanged>(Assert.Single(fx));
    }

    [Fact]
    public void Pause_while_paused_is_noop()
    {
        var e = Started();
        e.Pause(PauseReason.Lock);
        Assert.Empty(e.Pause(PauseReason.Lock));
        Assert.Empty(e.Pause(PauseReason.Suspend));
    }

    [Fact]
    public void Manual_pause_over_auto_pause_upgrades_to_manual()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Lock);
        _clock.Advance(M(2));

        var fx = e.Pause(PauseReason.Manual);
        var lockPause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Lock, lockPause.Reason);
        Assert.Equal(M(2), lockPause.EndUtc - lockPause.StartUtc);
        Assert.Equal(PauseReason.Manual, e.View.PauseReason);

        _clock.Advance(M(3));
        Assert.Empty(e.Resume(PauseReason.Lock));
        Assert.Equal(TimerState.Paused, e.View.State);

        var manual = Assert.Single(e.Resume().OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Manual, manual.Reason);
        Assert.Equal(lockPause.EndUtc, manual.StartUtc);
        Assert.Equal(M(3), manual.EndUtc - manual.StartUtc);
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(M(10), e.View.Active);
    }

    [Fact]
    public void View_while_paused_exposes_reason_and_activity()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(5));

        var v = e.View;
        Assert.Equal(TimerState.Paused, v.State);
        Assert.Equal(PauseReason.Manual, v.PauseReason);
        Assert.Equal(ActivityType.Sitting, v.StateBeforePause);
        Assert.Equal(ActivityType.Sitting, v.Current);
        Assert.Equal(M(10), v.Active);
        Assert.Null(e.NextDeadlineUtc());
        Assert.Empty(e.Tick());
    }

    [Fact]
    public void Skip_while_paused_closes_pause_inside_segment()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(5));

        var fx = e.Skip();
        var pause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(EndReason.Skip, closed.EndReason);
        Assert.Equal(600, closed.ActualSeconds);
        Assert.Equal(300, closed.PausedSeconds);
        Assert.Equal(T0 + M(15), closed.EndUtc);
        Assert.Equal(pause.Id, Assert.Single(closed.Pauses).Id);
        Assert.Equal(closed.EndUtc, pause.EndUtc);
        var started = Assert.Single(fx.OfType<SegmentStarted>()).Segment;
        Assert.Equal(ActivityType.Standing, started.Type);
        Assert.Equal(T0 + M(15), started.StartUtc);
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Null(e.View.PauseReason);
    }

    [Fact]
    public void SwitchTo_while_paused_closes_pause()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Lock);
        _clock.Advance(M(5));

        var fx = e.SwitchTo(ActivityType.Movement);
        Assert.Single(fx.OfType<PauseClosed>());
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(EndReason.ManualSwitch, closed.EndReason);
        Assert.Equal(300, closed.PausedSeconds);
        Assert.Equal(ActivityType.Movement, e.View.Current);
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Reset_while_paused_restarts_same_type()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(5));

        var fx = e.Reset();
        Assert.Single(fx.OfType<PauseClosed>());
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(EndReason.Reset, closed.EndReason);
        Assert.Equal(600, closed.ActualSeconds);
        Assert.Equal(ActivityType.Sitting, e.View.Current);
        Assert.Equal(TimerState.Running, e.View.State);
        Assert.Equal(TimeSpan.Zero, e.View.Active);
    }

    [Fact]
    public void EndDay_while_paused_closes_pause_segment_and_day()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(5));

        var fx = e.EndDay();
        Assert.Single(fx.OfType<PauseClosed>());
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(300, closed.PausedSeconds);
        Assert.Equal(T0 + M(15), Assert.Single(fx.OfType<DayEnded>()).EndUtc);
        Assert.Equal(TimerState.Idle, e.View.State);
    }

    [Fact]
    public void Confirm_after_idle_resume_that_fell_below_planned_still_transitions()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);

        // Ausente 5 min: el descuento retroactivo deja el activo en 59 min (< 60 planificados).
        _clock.Advance(M(4));
        e.Pause(PauseReason.Idle, _clock.UtcNow - M(5));
        Assert.Equal(M(59), e.View.Active);
        e.Resume(PauseReason.Idle);
        Assert.Equal(TimerState.Running, e.View.State);

        // El aviso de cambio ya se dio: "Ya cambié" sobre ese aviso sigue valiendo.
        var fx = e.Confirm();

        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(EndReason.PlannedTransition, closed.EndReason);
        Assert.Equal(ActivityType.Sitting, closed.Type);
        Assert.Equal(ActivityType.Standing, Assert.Single(fx.OfType<SegmentStarted>()).Segment.Type);
        Assert.Equal(TimerState.Running, e.View.State);
    }

    [Fact]
    public void Extend_and_snooze_while_paused_are_noops()
    {
        var e = Started();
        e.Pause(PauseReason.Manual);
        Assert.Empty(e.Extend(M(5)));
        Assert.Empty(e.Snooze(M(5)));
        Assert.Empty(e.Confirm());
    }

    [Fact]
    public void Pause_duration_is_clamped_to_zero_on_wall_jump_backward()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);
        _clock.JumpWall(TimeSpan.FromHours(-1));

        var pause = Assert.Single(e.Resume().OfType<PauseClosed>()).Pause;
        Assert.Equal(pause.StartUtc, pause.EndUtc);
    }

    [Fact]
    public void Retroactive_idle_in_awaiting_below_planned_resumes_running_then_silently_awaits()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        _clock.Advance(M(1));

        e.Pause(PauseReason.Idle, _clock.UtcNow - M(5));
        Assert.Equal(M(56), e.View.Active);
        e.Resume(PauseReason.Idle);
        Assert.Equal(TimerState.Running, e.View.State);

        _clock.Advance(M(4));
        var fx = e.Tick();
        Assert.Equal(TimerState.AwaitingConfirmation, e.View.State);
        Assert.Empty(fx.OfType<NotificationDue>());
        Assert.IsType<StateChanged>(Assert.Single(fx));
    }
}
