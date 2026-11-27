namespace StandFlow.Domain.Timer;

public static class ActivityCycle
{
    public static ActivityType Next(ActivityType current, bool movementEnabled) => current switch
    {
        ActivityType.Sitting => ActivityType.Standing,
        ActivityType.Standing => movementEnabled ? ActivityType.Movement : ActivityType.Sitting,
        ActivityType.Movement => ActivityType.Sitting,
        _ => throw new ArgumentOutOfRangeException(nameof(current), current, null),
    };
}
