using StandFlow.Domain.Entities;

namespace StandFlow.Application.Abstractions;

public interface IActivityRepository
{
    Task AddWorkDayAsync(WorkDay day, CancellationToken ct = default);
    Task UpdateWorkDayAsync(WorkDay day, CancellationToken ct = default);

    /// <summary>Inserta o actualiza el segmento y reemplaza por completo su colección de pausas.</summary>
    Task UpsertSegmentAsync(ActivitySegment segment, CancellationToken ct = default);
    Task DeleteSegmentAsync(Guid id, CancellationToken ct = default);
    Task<ActivitySegment?> GetSegmentAsync(Guid id, CancellationToken ct = default);

    /// <summary>Segmentos que intersectan [fromUtc, toUtc), con sus pausas. Un segmento en curso (sin fin) se trata como abierto.</summary>
    Task<IReadOnlyList<ActivitySegment>> GetSegmentsOverlappingAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default);

    /// <summary>True si [startUtc, endUtc) se solapa con algún segmento cerrado distinto de excludeId.</summary>
    Task<bool> OverlapsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, Guid excludeId, CancellationToken ct = default);
}
