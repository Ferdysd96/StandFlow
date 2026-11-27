using Microsoft.EntityFrameworkCore;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Entities;

namespace StandFlow.Infrastructure.Persistence.Repositories;

public sealed class SettingsRepository(IDbContextFactory<StandFlowDbContext> factory) : ISettingsRepository
{
    public async Task<UserSettings> GetAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Settings.AsNoTracking().FirstAsync(s => s.Id == 1, ct);
    }

    public async Task SaveAsync(UserSettings settings, CancellationToken ct = default)
    {
        settings.Id = 1;
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await db.Settings.AnyAsync(s => s.Id == 1, ct)) db.Settings.Update(settings);
        else db.Settings.Add(settings);
        await db.SaveChangesAsync(ct);
    }
}
