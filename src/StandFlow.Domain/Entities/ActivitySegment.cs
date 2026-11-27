namespace StandFlow.Domain.Entities;

public class ActivitySegment
{
    public Guid Id { get; set; }
    public Guid WorkDayId { get; set; }
    public ActivityType Type { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset? EndUtc { get; set; }
    public int PlannedSeconds { get; set; }
    public int ActualSeconds { get; set; }
    public int PausedSeconds { get; set; }
    public SegmentStatus Status { get; set; } = SegmentStatus.InProgress;
    public EndReason? EndReason { get; set; }
    public bool IsManuallyEdited { get; set; }
    public List<PauseInterval> Pauses { get; set; } = new();
}
