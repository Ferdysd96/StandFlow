using StandFlow.Domain.Entities;

namespace StandFlow.Application.Abstractions;

public interface IProfileRepository
{
    Task<IReadOnlyList<RoutineProfile>> GetAllAsync(CancellationToken ct = default);
    Task<RoutineProfile?> GetAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(RoutineProfile profile, CancellationToken ct = default);
    Task UpdateAsync(RoutineProfile profile, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
