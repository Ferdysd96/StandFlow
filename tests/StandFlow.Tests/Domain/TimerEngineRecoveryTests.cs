using System.Text.Json;

using StandFlow.Domain;
using StandFlow.Domain.Timer;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Domain;

public class TimerEngineRecoveryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeClock _clock = new(T0, TestZones.Minus3);

    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    private static readonly EngineSettings Settings =
        new(TransitionMode.ManualConfirm, M(1), PauseOnLock: true, IdleAutoPause: true);

    private TimerEngine Started()
    {
        var e = new TimerEngine(_clock, Settings, RoutineDurations.Moderate);
        e.StartDay(ActivityType.Sitting);
        return e;
    }

    private (TimerEngine Engine, IReadOnlyList<EngineEffect> Effects, RecoveryOutcome Outcome) Restore(
        EngineSnapshot snap, bool clean, DateTimeOffset checkpoint, DateTimeOffset? exitedAt = null) =>
        TimerEngine.Restore(snap, clean, checkpoint, exitedAt, _clock, Settings, RoutineDurations.Moderate);

    [Fact]
    public void Snapshot_roundtrip_json()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.Pause(PauseReason.Manual);

        var json = JsonSerializer.Serialize(e.ToSnapshot());
        var snap = JsonSerializer.Deserialize<EngineSnapshot>(json)!;
        var (restored, _, outcome) = Restore(snap, clean: false, checkpoint: _clock.UtcNow);

        Assert.Equal(RecoveryOutcome.Resumed, outcome);
        Assert.Equal(e.View, restored.View);
        Assert.Equal(TimerState.Paused, restored.View.State);
        Assert.Equal(M(10), restored.View.Active);
    }

    [Fact]
    public void Snapshot_of_idle_engine_restores_nothing()
    {
        var e = new TimerEngine(_clock, Settings, RoutineDurations.Moderate);
        var (restored, fx, outcome) = Restore(e.ToSnapshot(), clean: true, checkpoint: _clock.UtcNow, exitedAt: _clock.UtcNow);

        Assert.Equal(RecoveryOutcome.NothingToRestore, outcome);
        Assert.Empty(fx);
        Assert.Equal(TimerState.Idle, restored.View.State);
    }

    [Fact]
    public void Exit_and_return_same_day_resumes()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.AppExit();
        Assert.Equal(PauseReason.AppClosed, e.View.PauseReason);
        var exitedAt = _clock.UtcNow;
        var snap = e.ToSnapshot();
        _clock.Advance(TimeSpan.FromHours(1));

        var (restored, fx, outcome) = Restore(snap, clean: true, checkpoint: exitedAt, exitedAt: exitedAt);

        Assert.Equal(RecoveryOutcome.Resumed, outcome);
        Assert.Equal(TimerState.Running, restored.View.State);
        Assert.Equal(M(10), restored.View.Active);
        var pause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.AppClosed, pause.Reason);
        Assert.Equal(TimeSpan.FromHours(1), pause.EndUtc - pause.StartUtc);
        Assert.IsType<StateChanged>(fx[^1]);

        _clock.Advance(M(5));
        Assert.Equal(M(15), restored.View.Active);
    }

    [Fact]
    public void Exit_after_planned_returns_awaiting()
    {
        var e = Started();
        _clock.Advance(M(60));
        e.Tick();
        _clock.Advance(M(5));
        e.AppExit();
        var exitedAt = _clock.UtcNow;
        var snap = e.ToSnapshot();
        _clock.Advance(M(30));

        var (restored, _, outcome) = Restore(snap, clean: true, checkpoint: exitedAt, exitedAt: exitedAt);

        Assert.Equal(RecoveryOutcome.Resumed, outcome);
        Assert.Equal(TimerState.AwaitingConfirmation, restored.View.State);
        Assert.Equal(M(65), restored.View.Active);
    }

    [Fact]
    public void Exit_and_return_next_day_closes_at_exit()
    {
        var e = Started();
        _clock.Advance(M(10));
        e.AppExit();
        var exitedAt = _clock.UtcNow;
        var snap = e.ToSnapshot();
        _clock.Advance(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) - _clock.UtcNow);

        var (restored, fx, outcome) = Restore(snap, clean: true, checkpoint: exitedAt, exitedAt: exitedAt);

        Assert.Equal(RecoveryOutcome.ClosedDayAfterExit, outcome);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        var at = new DateTimeOffset(2026, 11, 30, 12, 10, 0, TimeSpan.Zero);
        Assert.Equal(at, closed.EndUtc);
        Assert.Equal(0, closed.PausedSeconds);
        Assert.Empty(closed.Pauses);
        Assert.Equal(EndReason.DayEnded, closed.EndReason);
        var dayEnded = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(at, dayEnded.EndUtc);
        Assert.Equal(EndReason.DayEnded, dayEnded.Reason);
        Assert.Equal(TimerState.Idle, restored.View.State);
    }

    [Fact]
    public void Crash_under_15m_resumes_with_recovery_pause()
    {
        var e = Started();
        _clock.Advance(M(10));
        var checkpoint = _clock.UtcNow;
        var snap = e.ToSnapshot();
        _clock.Advance(M(12));

        var (restored, fx, outcome) = Restore(snap, clean: false, checkpoint: checkpoint);

        Assert.Equal(RecoveryOutcome.Resumed, outcome);
        Assert.Equal(TimerState.Running, restored.View.State);
        Assert.Equal(M(10), restored.View.Active);
        var pause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(PauseReason.Recovery, pause.Reason);
        Assert.Equal(M(12), pause.EndUtc - pause.StartUtc);
        Assert.Equal(checkpoint, pause.StartUtc);
    }

    [Fact]
    public void Crash_over_15m_closes_interrupted()
    {
        var e = Started();
        _clock.Advance(M(10));
        var checkpoint = _clock.UtcNow;
        var snap = e.ToSnapshot();
        _clock.Advance(M(20));

        var (restored, fx, outcome) = Restore(snap, clean: false, checkpoint: checkpoint);

        Assert.Equal(RecoveryOutcome.ClosedAfterCrash, outcome);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(SegmentStatus.Interrupted, closed.Status);
        Assert.Equal(EndReason.RecoveredAfterCrash, closed.EndReason);
        Assert.Equal(600, closed.ActualSeconds);
        Assert.Equal(checkpoint, closed.EndUtc);
        var dayEnded = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(EndReason.RecoveredAfterCrash, dayEnded.Reason);
        Assert.Equal(checkpoint, dayEnded.EndUtc);
        Assert.Equal(TimerState.Idle, restored.View.State);
    }

    [Fact]
    public void AutoEnd_in_the_past_trims_active()
    {
        var e = Started();
        _clock.Advance(M(40));

        var fx = e.AutoEnd(new DateTimeOffset(2026, 11, 30, 12, 25, 0, TimeSpan.Zero));

        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(1500, closed.ActualSeconds);
        Assert.Equal(EndReason.DayAutoEnded, closed.EndReason);
        var dayEnded = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 12, 25, 0, TimeSpan.Zero), dayEnded.EndUtc);
        Assert.Equal(EndReason.DayAutoEnded, dayEnded.Reason);
        Assert.Equal(TimerState.Idle, e.View.State);
    }

    [Fact]
    public void AutoEnd_closes_open_pause_at_t()
    {
        var e = Started();
        _clock.Advance(M(20));
        e.Pause(PauseReason.Idle, _clock.UtcNow);
        _clock.Advance(M(30));

        var fx = e.AutoEnd(new DateTimeOffset(2026, 11, 30, 12, 30, 0, TimeSpan.Zero));

        var pause = Assert.Single(fx.OfType<PauseClosed>()).Pause;
        Assert.Equal(M(10), pause.EndUtc - pause.StartUtc);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(1200, closed.ActualSeconds);
        Assert.Equal(600, closed.PausedSeconds);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 12, 30, 0, TimeSpan.Zero), closed.EndUtc);
    }

    [Fact]
    public void AutoEnd_discards_pauses_after_t()
    {
        var e = Started();
        _clock.Advance(M(20));
        e.Pause(PauseReason.Manual);
        _clock.Advance(M(10));
        e.Resume();
        _clock.Advance(M(10));

        // t = 12:15 cae antes de la pausa (12:20-12:30): la pausa se descarta y el activo queda en 15 min.
        var fx = e.AutoEnd(new DateTimeOffset(2026, 11, 30, 12, 15, 0, TimeSpan.Zero));

        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(900, closed.ActualSeconds);
        Assert.Equal(0, closed.PausedSeconds);
        Assert.Empty(closed.Pauses);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 12, 15, 0, TimeSpan.Zero), closed.EndUtc);
    }

    [Fact]
    public void Suspend_across_midnight_autoends()
    {
        _clock.Advance(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero) - _clock.UtcNow);
        var e = Started();
        _clock.Advance(M(30));
        e.Pause(PauseReason.Suspend);
        _clock.Sleep(TimeSpan.FromHours(9), monotonicIncludesSleep: false);

        var fx = e.Resume(PauseReason.Suspend);

        var at = new DateTimeOffset(2026, 12, 1, 2, 30, 0, TimeSpan.Zero);
        var dayEnded = Assert.Single(fx.OfType<DayEnded>());
        Assert.Equal(at, dayEnded.EndUtc);
        Assert.Equal(EndReason.DayAutoEnded, dayEnded.Reason);
        var closed = Assert.Single(fx.OfType<SegmentClosed>()).Segment;
        Assert.Equal(1800, closed.ActualSeconds);
        Assert.Equal(at, closed.EndUtc);
        Assert.Empty(fx.OfType<PauseClosed>());
        Assert.Equal(TimerState.Idle, e.View.State);
    }
}
