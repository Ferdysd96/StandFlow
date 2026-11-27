using StandFlow.Domain;
using StandFlow.Domain.Policies;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Domain;

public class WorkdayPolicyTests
{
    private static readonly WorkSchedule Schedule = new(
        DayOfWeekFlags.Monday | DayOfWeekFlags.Tuesday | DayOfWeekFlags.Wednesday | DayOfWeekFlags.Thursday | DayOfWeekFlags.Friday,
        new TimeOnly(9, 0), new TimeOnly(18, 0));

    private static DateTimeOffset Local(int y, int mo, int d, int h, int mi, int s = 0)
        => new DateTimeOffset(new DateTime(y, mo, d, h, mi, s), TimeSpan.FromHours(-3)).ToUniversalTime();

    private static WorkdayContext Ctx(DateTimeOffset now, DateOnly? open = null, DateTimeOffset? lastInput = null,
        bool keep = false, bool endShown = false, DateOnly? startShownFor = null)
        => new(now, TestZones.Minus3, Schedule, TimeSpan.FromMinutes(5), open, lastInput, keep, endShown, startShownFor);

    private static readonly DateOnly Mon = new(2026, 11, 30);

    [Fact]
    public void Start_prompt_at_start_time()
        => Assert.True(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 9, 0))).ShowStartPrompt);

    [Fact]
    public void Start_prompt_when_app_starts_late()
    {
        Assert.True(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 9, 20))).ShowStartPrompt);
        Assert.False(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 30))).ShowStartPrompt);
        Assert.False(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 28, 10, 0))).ShowStartPrompt);
        Assert.False(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 9, 20), startShownFor: Mon)).ShowStartPrompt);
    }

    [Fact]
    public void End_prompt_at_end_time()
        => Assert.True(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 0), open: Mon)).ShowEndPrompt);

    [Fact]
    public void Autoend_after_30m_idle()
        => Assert.Equal(Local(2026, 11, 30, 18, 5),
            WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 40), Mon, Local(2026, 11, 30, 18, 5), endShown: true)).AutoEndAtUtc);

    [Fact]
    public void Idle_is_measured_from_work_end_not_from_earlier_last_input()
    {
        var last = Local(2026, 11, 30, 17, 0);
        Assert.Null(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 10), Mon, last, endShown: true)).AutoEndAtUtc);
        Assert.Equal(last, WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 31), Mon, last, endShown: true)).AutoEndAtUtc);
    }

    [Fact]
    public void NextCheck_wait_uses_idle_since_work_end()
    {
        var now = Local(2026, 11, 30, 18, 10);
        Assert.Equal(now.AddMinutes(1),
            WorkdayPolicy.NextCheckUtc(Ctx(now, Mon, Local(2026, 11, 30, 17, 0), endShown: true)));
    }

    [Fact]
    public void No_start_prompt_exactly_at_end_time()
        => Assert.False(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 0))).ShowStartPrompt);

    [Fact]
    public void Midnight_without_last_input_ends_at_235959()
        => Assert.Equal(Local(2026, 11, 30, 23, 59, 59),
            WorkdayPolicy.Evaluate(Ctx(Local(2026, 12, 1, 0, 0, 5), Mon, null)).AutoEndAtUtc);

    [Fact]
    public void No_autoend_when_keep_working()
        => Assert.Null(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 40), Mon, Local(2026, 11, 30, 18, 5), keep: true, endShown: true)).AutoEndAtUtc);

    [Fact]
    public void No_autoend_if_active()
        => Assert.Null(WorkdayPolicy.Evaluate(Ctx(Local(2026, 11, 30, 18, 40), Mon, Local(2026, 11, 30, 18, 35), endShown: true)).AutoEndAtUtc);

    [Fact]
    public void Midnight_idle_ends_at_last_input()
        => Assert.Equal(Local(2026, 11, 30, 23, 10),
            WorkdayPolicy.Evaluate(Ctx(Local(2026, 12, 1, 0, 0, 5), Mon, Local(2026, 11, 30, 23, 10))).AutoEndAtUtc);

    [Fact]
    public void Midnight_active_ends_at_235959()
        => Assert.Equal(Local(2026, 11, 30, 23, 59, 59),
            WorkdayPolicy.Evaluate(Ctx(Local(2026, 12, 1, 0, 0, 5), Mon, Local(2026, 11, 30, 23, 58))).AutoEndAtUtc);

    [Fact]
    public void Midnight_takes_precedence_even_if_keep_working()
        => Assert.Equal(Local(2026, 11, 30, 23, 10),
            WorkdayPolicy.Evaluate(Ctx(Local(2026, 12, 1, 0, 0, 5), Mon, Local(2026, 11, 30, 23, 10), keep: true, endShown: true)).AutoEndAtUtc);

    [Fact]
    public void NextCheck_is_next_start_before_work()
    {
        var now = Local(2026, 11, 30, 8, 0);
        Assert.Equal(Local(2026, 11, 30, 9, 0), WorkdayPolicy.NextCheckUtc(Ctx(now)));
    }

    [Fact]
    public void NextCheck_is_end_when_open_during_day()
    {
        var now = Local(2026, 11, 30, 10, 0);
        Assert.Equal(Local(2026, 11, 30, 18, 0), WorkdayPolicy.NextCheckUtc(Ctx(now, Mon)));
    }

    [Fact]
    public void NextCheck_is_midnight_in_evening_and_one_minute_while_waiting()
    {
        var evening = Local(2026, 11, 30, 20, 0);
        Assert.Equal(Local(2026, 12, 1, 0, 0), WorkdayPolicy.NextCheckUtc(Ctx(evening, Mon, Local(2026, 11, 30, 19, 0), endShown: true)));
        var waiting = Local(2026, 11, 30, 18, 20);
        Assert.Equal(waiting.AddMinutes(1), WorkdayPolicy.NextCheckUtc(Ctx(waiting, Mon, Local(2026, 11, 30, 18, 10), endShown: true)));
    }

    [Fact]
    public void NextCheck_is_always_after_now()
    {
        var now = Local(2026, 11, 30, 9, 0);
        Assert.True(WorkdayPolicy.NextCheckUtc(Ctx(now)) > now);
    }
}
