using StandFlow.Application.Sessions;
using StandFlow.Domain;
using StandFlow.Domain.Statistics;
using StandFlow.Domain.Timer;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Application;

public class LiveExtrapolatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid SegId = Guid.NewGuid();

    private static TimeSpan M(double minutes) => TimeSpan.FromMinutes(minutes);

    private readonly FakeClock _clock = new(T0, TestZones.Minus3);

    /// <summary>Vista publicada "ahora": segmento en curso que empezó hace <paramref name="active"/> (+ pausa).</summary>
    private SessionSnapshotView View(TimerState state, ActivityType current, TimeSpan active, TimeSpan planned,
        TimeSpan sitting = default, TimeSpan standing = default, TimeSpan movement = default, TimeSpan? goal = null,
        TimeSpan pausedTail = default, TimeSpan movementGoal = default)
    {
        var now = _clock.UtcNow;
        var start = now - active - pausedTail;
        IReadOnlyList<PauseSpan> pauses = pausedTail > TimeSpan.Zero
            ? [new PauseSpan(now - pausedTail, now, PauseReason.Manual)]
            : [];
        var live = new SegmentRecord(SegId, current, start, now, (int)planned.TotalSeconds, (int)active.TotalSeconds,
            (int)pausedTail.TotalSeconds, SegmentStatus.InProgress, null, false, pauses);
        var engine = new EngineView(state, current, ActivityType.Standing,
            state == TimerState.Paused ? PauseReason.Manual : null, active, planned,
            active < planned ? planned - active : TimeSpan.Zero, active > planned ? active - planned : TimeSpan.Zero,
            Guid.NewGuid(), SegId, start, DateOnly.FromDateTime(now.UtcDateTime),
            state == TimerState.Paused ? current : null);
        return new SessionSnapshotView(engine, sitting, standing, movement, goal ?? M(120), [live], false, null,
            _clock.MonotonicTimestamp, 1, movementGoal);
    }

    [Fact]
    public void Running_advances_active_remaining_totals_and_live_segment()
    {
        var v = View(TimerState.Running, ActivityType.Sitting, M(10), M(30), sitting: M(40));
        _clock.Advance(TimeSpan.FromSeconds(90));

        var live = LiveExtrapolator.Extrapolate(v, _clock);

        Assert.Equal(M(11.5), live.Active);
        Assert.Equal(M(18.5), live.Remaining);
        Assert.Equal(TimeSpan.Zero, live.Overtime);
        Assert.Equal(11.5 / 30, live.Progress, 6);
        Assert.Equal(M(41.5), live.TodaySitting);
        Assert.Equal(TimeSpan.Zero, live.TodayStanding);
        var seg = Assert.Single(live.TodaySegments);
        Assert.Equal(_clock.UtcNow, seg.EndUtc);
        Assert.Empty(seg.Pauses);
    }

    [Fact]
    public void Paused_does_not_advance_but_extends_open_pause()
    {
        var v = View(TimerState.Paused, ActivityType.Standing, M(5), M(30), standing: M(20), pausedTail: M(2));
        _clock.Advance(M(3));

        var live = LiveExtrapolator.Extrapolate(v, _clock);

        Assert.Equal(M(5), live.Active);
        Assert.Equal(M(25), live.Remaining);
        Assert.Equal(M(20), live.TodayStanding);
        var seg = Assert.Single(live.TodaySegments);
        Assert.Equal(_clock.UtcNow, seg.EndUtc);
        var pause = Assert.Single(seg.Pauses);
        Assert.Equal(_clock.UtcNow, pause.EndUtc);
        Assert.Equal(M(5), pause.EndUtc - pause.StartUtc);
    }

    [Fact]
    public void Awaiting_counts_overtime()
    {
        var v = View(TimerState.AwaitingConfirmation, ActivityType.Sitting, M(30), M(30), sitting: M(30));
        _clock.Advance(M(2));

        var live = LiveExtrapolator.Extrapolate(v, _clock);

        Assert.Equal(M(32), live.Active);
        Assert.Equal(TimeSpan.Zero, live.Remaining);
        Assert.Equal(M(2), live.Overtime);
        Assert.Equal(1, live.Progress);
        Assert.Equal(M(32), live.TodaySitting);
    }

    [Fact]
    public void New_snapshot_resets_the_delta()
    {
        var old = View(TimerState.Running, ActivityType.Sitting, M(10), M(30), sitting: M(10));
        _clock.Advance(M(1));
        Assert.Equal(M(11), LiveExtrapolator.Extrapolate(old, _clock).Active);

        var fresh = View(TimerState.Running, ActivityType.Sitting, M(11), M(30), sitting: M(11));
        var live = LiveExtrapolator.Extrapolate(fresh, _clock);

        Assert.Equal(M(11), live.Active);
        Assert.Equal(M(11), live.TodaySitting);
        Assert.Equal(TimeSpan.Zero, live.SinceComputed);
    }

    [Fact]
    public void Goal_progress_includes_live_standing_and_clamps()
    {
        var v = View(TimerState.Running, ActivityType.Standing, M(5), M(30), standing: M(110), goal: M(120));
        _clock.Advance(M(5));
        Assert.Equal(115.0 / 120, LiveExtrapolator.Extrapolate(v, _clock).GoalProgress, 6);

        _clock.Advance(M(10));
        var live = LiveExtrapolator.Extrapolate(v, _clock);
        Assert.Equal(M(125), live.TodayStanding);
        Assert.Equal(1, live.GoalProgress);
    }

    [Fact]
    public void Movement_goal_progress_includes_live_movement_and_clamps()
    {
        var v = View(TimerState.Running, ActivityType.Movement, M(2), M(5), movement: M(8), movementGoal: M(10));
        _clock.Advance(M(1));
        Assert.Equal(9.0 / 10, LiveExtrapolator.Extrapolate(v, _clock).MovementGoalProgress, 6);

        _clock.Advance(M(5));
        var live = LiveExtrapolator.Extrapolate(v, _clock);
        Assert.Equal(M(14), live.TodayMovement);
        Assert.Equal(1, live.MovementGoalProgress);
    }

    [Fact]
    public void Movement_goal_progress_ignores_other_activities_and_stays_zero_without_goal()
    {
        var standing = View(TimerState.Running, ActivityType.Standing, M(5), M(30), movement: M(4), movementGoal: M(10));
        _clock.Advance(M(5));
        Assert.Equal(4.0 / 10, LiveExtrapolator.Extrapolate(standing, _clock).MovementGoalProgress, 6);

        var noGoal = View(TimerState.Running, ActivityType.Movement, M(1), M(5), movement: M(4));
        _clock.Advance(M(1));
        Assert.Equal(0, LiveExtrapolator.Extrapolate(noGoal, _clock).MovementGoalProgress);
    }

    [Fact]
    public void No_goal_and_idle_stay_still()
    {
        var idle = SessionSnapshotView.Empty with { TodaySitting = M(30), ComputedAtTimestamp = _clock.MonotonicTimestamp };
        _clock.Advance(M(5));

        var live = LiveExtrapolator.Extrapolate(idle, _clock);

        Assert.Equal(M(30), live.TodaySitting);
        Assert.Equal(TimeSpan.Zero, live.Active);
        Assert.Equal(0, live.Progress);
        Assert.Equal(0, live.GoalProgress);
        Assert.Equal(0, live.MovementGoalProgress);
    }
}
