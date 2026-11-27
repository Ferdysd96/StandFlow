using Microsoft.EntityFrameworkCore;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Entities;

namespace StandFlow.Infrastructure.Persistence.Repositories;

public sealed class ProfileRepository(IDbContextFactory<StandFlowDbContext> factory) : IProfileRepository
{
    public async Task<IReadOnlyList<RoutineProfile>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Profiles.AsNoTracking().OrderByDescending(p => p.IsBuiltIn).ThenBy(p => p.SittingMinutes).ThenBy(p => p.Name).ToListAsync(ct);
    }

    public async Task<RoutineProfile?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Profiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task AddAsync(RoutineProfile profile, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Profiles.Add(profile);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(RoutineProfile profile, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Profiles.Update(profile);
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Profiles.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
    }
}
