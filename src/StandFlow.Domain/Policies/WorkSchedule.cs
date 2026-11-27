namespace StandFlow.Domain.Policies;

public record WorkSchedule(DayOfWeekFlags Days, TimeOnly Start, TimeOnly End)
{
    public bool IsWorkDay(DateOnly d) => (Days & ToFlag(d.DayOfWeek)) != 0;

    private static DayOfWeekFlags ToFlag(DayOfWeek d) => d switch
    {
        DayOfWeek.Monday => DayOfWeekFlags.Monday,
        DayOfWeek.Tuesday => DayOfWeekFlags.Tuesday,
        DayOfWeek.Wednesday => DayOfWeekFlags.Wednesday,
        DayOfWeek.Thursday => DayOfWeekFlags.Thursday,
        DayOfWeek.Friday => DayOfWeekFlags.Friday,
        DayOfWeek.Saturday => DayOfWeekFlags.Saturday,
        _ => DayOfWeekFlags.Sunday,
    };
}
