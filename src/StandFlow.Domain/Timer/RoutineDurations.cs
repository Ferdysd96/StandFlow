namespace StandFlow.Domain.Timer;

public record RoutineDurations(TimeSpan Sitting, TimeSpan Standing, TimeSpan Movement, bool MovementEnabled)
{
    public static RoutineDurations Moderate { get; } =
        new(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(5), true);

    public TimeSpan For(ActivityType t) => t switch
    {
        ActivityType.Sitting => Sitting,
        ActivityType.Standing => Standing,
        ActivityType.Movement => Movement,
        _ => throw new ArgumentOutOfRangeException(nameof(t), t, null),
    };
}
