namespace StandFlow.Domain.Entities;

public class TimerSnapshot
{
    public int Id { get; set; } = 1;
    public string EngineJson { get; set; } = "";
    public DateTimeOffset LastCheckpointUtc { get; set; }
    public bool ExitedCleanly { get; set; }
    public DateTimeOffset? ExitedAtUtc { get; set; }
}
