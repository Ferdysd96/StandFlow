namespace StandFlow.Domain.Entities;

public class WorkDay
{
    public Guid Id { get; set; }
    public DateOnly LocalDate { get; set; }
    public DateTimeOffset StartedUtc { get; set; }
    public DateTimeOffset? EndedUtc { get; set; }

    /// <summary>Duraciones vigentes al inicio de la jornada (JSON).</summary>
    public string ProfileSnapshot { get; set; } = "";
}
