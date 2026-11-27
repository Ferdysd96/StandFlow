namespace StandFlow.Domain.Statistics;

/// <summary>Pausa dentro de un segmento (instantes UTC).</summary>
public sealed record PauseSpan(DateTimeOffset StartUtc, DateTimeOffset EndUtc, PauseReason Reason);

/// <summary>
/// Segmento tal como lo consumen los cálculos. Para un segmento <see cref="SegmentStatus.InProgress"/> quien llama
/// informa EndUtc = ahora y las pausas cerradas más la abierta truncada en ahora.
/// </summary>
public sealed record SegmentRecord(
    Guid Id, ActivityType Type, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int PlannedSeconds,
    int ActualSeconds, int PausedSeconds, SegmentStatus Status, EndReason? EndReason, bool IsManuallyEdited,
    IReadOnlyList<PauseSpan> Pauses);
