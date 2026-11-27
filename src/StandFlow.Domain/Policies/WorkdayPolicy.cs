namespace StandFlow.Domain.Policies;

public record WorkdayContext(
    DateTimeOffset NowUtc,
    TimeZoneInfo Zone,
    WorkSchedule Schedule,
    TimeSpan IdleThreshold,
    DateOnly? OpenDayDate,
    DateTimeOffset? LastInputUtc,
    bool KeepWorkingChosen,
    bool EndPromptShown,
    DateOnly? StartPromptShownFor);

public record WorkdayDecision(bool ShowStartPrompt, bool ShowEndPrompt, DateTimeOffset? AutoEndAtUtc);

public static class WorkdayPolicy
{
    private static readonly TimeSpan IdleAfterEnd = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan WaitPoll = TimeSpan.FromMinutes(1);

    public static WorkdayDecision Evaluate(WorkdayContext c)
    {
        var local = TimeZoneInfo.ConvertTime(c.NowUtc, c.Zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var s = c.Schedule;

        var showStart = c.OpenDayDate is null
            && s.IsWorkDay(today)
            && time >= s.Start && time < s.End
            && c.StartPromptShownFor != today;

        var showEnd = c.OpenDayDate == today && time >= s.End && !c.EndPromptShown;

        DateTimeOffset? autoEnd = null;
        if (c.OpenDayDate is { } open)
        {
            if (open < today)
            {
                var midnight = LocalToUtc(open.AddDays(1), TimeOnly.MinValue, c.Zone);
                autoEnd = c.LastInputUtc is { } l && l < midnight - c.IdleThreshold
                    ? l
                    : midnight - TimeSpan.FromSeconds(1);
            }
            else if (open == today && c.EndPromptShown && !c.KeepWorkingChosen && time >= s.End
                && c.LastInputUtc is { } li && c.NowUtc - li >= IdleAfterEnd)
            {
                autoEnd = li;
            }
        }

        return new WorkdayDecision(showStart, showEnd, autoEnd);
    }

    public static DateTimeOffset NextCheckUtc(WorkdayContext c)
    {
        var now = c.NowUtc;
        var local = TimeZoneInfo.ConvertTime(now, c.Zone);
        var today = DateOnly.FromDateTime(local.DateTime);
        var time = TimeOnly.FromDateTime(local.DateTime);

        var best = LocalToUtc(today.AddDays(1), TimeOnly.MinValue, c.Zone);

        for (var i = 0; i <= 8; i++)
        {
            var day = today.AddDays(i);
            var end = LocalToUtc(day, c.Schedule.End, c.Zone);
            if (end > now && end < best) best = end;
            if (c.Schedule.IsWorkDay(day))
            {
                var start = LocalToUtc(day, c.Schedule.Start, c.Zone);
                if (start > now && start < best) best = start;
            }
        }

        var waiting = c.OpenDayDate == today && c.EndPromptShown && !c.KeepWorkingChosen
            && time >= c.Schedule.End && c.LastInputUtc is { } li && now - li < IdleAfterEnd;
        if (waiting && now + WaitPoll < best) best = now + WaitPoll;

        return best;
    }

    private static DateTimeOffset LocalToUtc(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var dt = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(dt)) dt = dt.AddHours(1);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(dt, zone), TimeSpan.Zero);
    }
}
