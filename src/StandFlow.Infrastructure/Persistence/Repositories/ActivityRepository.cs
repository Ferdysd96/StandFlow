using Microsoft.EntityFrameworkCore;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Entities;

namespace StandFlow.Infrastructure.Persistence.Repositories;

public sealed class ActivityRepository(IDbContextFactory<StandFlowDbContext> factory) : IActivityRepository
{
    public async Task AddWorkDayAsync(WorkDay day, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.WorkDays.Add(day);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateWorkDayAsync(WorkDay day, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.WorkDays.Update(day);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpsertSegmentAsync(ActivitySegment segment, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var pauses = segment.Pauses.ToList();
        foreach (var p in pauses) p.SegmentId = segment.Id;

        if (await db.Segments.AnyAsync(s => s.Id == segment.Id, ct))
        {
            await db.Pauses.Where(p => p.SegmentId == segment.Id).ExecuteDeleteAsync(ct);
            segment.Pauses = new List<PauseInterval>();
            db.Entry(segment).State = EntityState.Modified;
            db.Pauses.AddRange(pauses);
        }
        else
        {
            db.Segments.Add(segment);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        segment.Pauses = pauses;
    }

    public async Task DeleteSegmentAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Segments.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task<ActivitySegment?> GetSegmentAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Segments.AsNoTracking().Include(s => s.Pauses).FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    public async Task<IReadOnlyList<ActivitySegment>> GetSegmentsOverlappingAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Segments.AsNoTracking().Include(s => s.Pauses)
            .Where(s => s.StartUtc < toUtc && (s.EndUtc == null || s.EndUtc > fromUtc))
            .OrderBy(s => s.StartUtc)
            .ToListAsync(ct);
    }

    public async Task<bool> OverlapsAsync(DateTimeOffset startUtc, DateTimeOffset endUtc, Guid excludeId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Segments.AsNoTracking()
            .AnyAsync(s => s.Id != excludeId && s.EndUtc != null && s.StartUtc < endUtc && s.EndUtc > startUtc, ct);
    }
}
