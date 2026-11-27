namespace StandFlow.Domain.Entities;

public class PauseInterval
{
    public Guid Id { get; set; }
    public Guid SegmentId { get; set; }
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset? EndUtc { get; set; }
    public PauseReason Reason { get; set; }
}
