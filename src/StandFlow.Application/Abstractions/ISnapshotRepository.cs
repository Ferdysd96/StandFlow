using StandFlow.Domain.Entities;

namespace StandFlow.Application.Abstractions;

public interface ISnapshotRepository
{
    Task<TimerSnapshot?> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(TimerSnapshot snapshot, CancellationToken ct = default);
}
