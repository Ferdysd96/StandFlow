using StandFlow.Domain.Timer;

namespace StandFlow.Domain.Entities;

public class RoutineProfile
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public int SittingMinutes { get; set; }
    public int StandingMinutes { get; set; }
    public int MovementMinutes { get; set; }
    public bool MovementEnabled { get; set; }
    public bool IsBuiltIn { get; set; }

    public RoutineDurations ToDurations() => new(
        TimeSpan.FromMinutes(SittingMinutes),
        TimeSpan.FromMinutes(StandingMinutes),
        TimeSpan.FromMinutes(MovementMinutes),
        MovementEnabled);
}
