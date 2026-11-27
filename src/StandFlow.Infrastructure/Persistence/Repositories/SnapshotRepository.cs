using Microsoft.EntityFrameworkCore;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Entities;

namespace StandFlow.Infrastructure.Persistence.Repositories;

public sealed class SnapshotRepository(IDbContextFactory<StandFlowDbContext> factory) : ISnapshotRepository
{
    public async Task<TimerSnapshot?> LoadAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Snapshots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1, ct);
    }

    public async Task SaveAsync(TimerSnapshot snapshot, CancellationToken ct = default)
    {
        snapshot.Id = 1;
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Snapshots.AnyAsync(s => s.Id == 1, ct)) db.Snapshots.Update(snapshot);
        else db.Snapshots.Add(snapshot);
        await db.SaveChangesAsync(ct);
    }
}
