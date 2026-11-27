#pragma warning disable xUnit1051 // los repos no se cancelan en estos tests
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using StandFlow.Domain;
using StandFlow.Domain.Entities;
using StandFlow.Infrastructure;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Tests.Fakes;

namespace StandFlow.Tests.Infrastructure;

public class PersistenceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 2, 12, 0, 0, 123, TimeSpan.Zero);

    private static async Task<(TestDb db, Guid dayId)> WithDayAsync()
    {
        var db = await TestDb.CreateAsync();
        var day = new WorkDay { Id = Guid.NewGuid(), LocalDate = new DateOnly(2026, 3, 2), StartedUtc = T0, ProfileSnapshot = "{}" };
        await db.Activity.AddWorkDayAsync(day);
        return (db, day.Id);
    }

    private static ActivitySegment Seg(Guid dayId, DateTimeOffset start, DateTimeOffset? end, params PauseInterval[] pauses) => new()
    {
        Id = Guid.NewGuid(), WorkDayId = dayId, Type = ActivityType.Standing, StartUtc = start, EndUtc = end,
        PlannedSeconds = 1800, Pauses = pauses.ToList(),
    };

    private static PauseInterval Pause(DateTimeOffset s, DateTimeOffset? e) =>
        new() { Id = Guid.NewGuid(), StartUtc = s, EndUtc = e, Reason = PauseReason.Manual };

    [Fact]
    public async Task Migrate_seeds_profiles_and_settings()
    {
        using var db = await TestDb.CreateAsync();
        var profiles = await db.Profiles.GetAllAsync();
        Assert.Equal(4, profiles.Count);
        var mod = profiles.Single(p => p.Id == Seed.ModerateId);
        Assert.Equal("Moderado", mod.Name);
        Assert.Equal((60, 30, 5), (mod.SittingMinutes, mod.StandingMinutes, mod.MovementMinutes));
        Assert.True(mod.IsBuiltIn);
        Assert.False(profiles.Single(p => p.Id == Seed.CustomId).IsBuiltIn);
        var s = await db.Settings.GetAsync();
        Assert.Equal(Seed.ModerateId, s.ActiveProfileId);
        Assert.Equal(120, s.DailyStandingGoalMinutes);
        Assert.Equal(new TimeOnly(9, 0), s.WorkStart);
    }

    [Fact]
    public async Task Segment_roundtrip_with_pauses()
    {
        var (db, dayId) = await WithDayAsync();
        using var _ = db;
        var seg = Seg(dayId, T0, T0.AddMinutes(30),
            Pause(T0.AddMinutes(5), T0.AddMinutes(6)), Pause(T0.AddMinutes(10), null));
        await db.Activity.UpsertSegmentAsync(seg);
        var got = await db.Activity.GetSegmentAsync(seg.Id);
        Assert.NotNull(got);
        Assert.Equal(2, got.Pauses.Count);
        Assert.Equal(T0, got.StartUtc);
        Assert.Equal(T0.AddMinutes(30), got.EndUtc);
        var ordered = got.Pauses.OrderBy(p => p.StartUtc).ToList();
        Assert.Equal(T0.AddMinutes(5), ordered[0].StartUtc);
        Assert.Equal(T0.AddMinutes(6), ordered[0].EndUtc);
        Assert.Null(ordered[1].EndUtc);
    }

    [Fact]
    public async Task Upsert_replaces_pauses()
    {
        var (db, dayId) = await WithDayAsync();
        using var _ = db;
        var p1 = Pause(T0.AddMinutes(1), T0.AddMinutes(2));
        var p2 = Pause(T0.AddMinutes(3), T0.AddMinutes(4));
        var seg = Seg(dayId, T0, T0.AddMinutes(30), p1, p2);
        await db.Activity.UpsertSegmentAsync(seg);
        seg.Pauses = [p1];
        seg.ActualSeconds = 99;
        await db.Activity.UpsertSegmentAsync(seg);
        var got = await db.Activity.GetSegmentAsync(seg.Id);
        Assert.Single(got!.Pauses);
        Assert.Equal(p1.Id, got.Pauses[0].Id);
        Assert.Equal(99, got.ActualSeconds);
    }

    [Fact]
    public async Task Overlapping_query_includes_crossing()
    {
        var (db, dayId) = await WithDayAsync();
        using var _ = db;
        var start = new DateTimeOffset(2026, 3, 2, 23, 30, 0, TimeSpan.Zero);
        var seg = Seg(dayId, start, start.AddHours(1));
        await db.Activity.UpsertSegmentAsync(seg);
        var from = new DateTimeOffset(2026, 3, 3, 0, 0, 0, TimeSpan.Zero);
        var hits = await db.Activity.GetSegmentsOverlappingAsync(from, from.AddHours(1));
        Assert.Contains(hits, s => s.Id == seg.Id);
        var none = await db.Activity.GetSegmentsOverlappingAsync(from.AddMinutes(30), from.AddHours(1));
        Assert.Empty(none);
    }

    [Fact]
    public async Task Overlaps_detects_and_excludes_self()
    {
        var (db, dayId) = await WithDayAsync();
        using var _ = db;
        var seg = Seg(dayId, T0, T0.AddMinutes(30));
        await db.Activity.UpsertSegmentAsync(seg);
        Assert.True(await db.Activity.OverlapsAsync(T0.AddMinutes(10), T0.AddMinutes(40), Guid.NewGuid()));
        Assert.False(await db.Activity.OverlapsAsync(T0.AddMinutes(10), T0.AddMinutes(40), seg.Id));
        Assert.False(await db.Activity.OverlapsAsync(T0.AddMinutes(30), T0.AddMinutes(40), Guid.NewGuid()));
    }

    [Fact]
    public async Task Delete_cascades_pauses()
    {
        var (db, dayId) = await WithDayAsync();
        using var _ = db;
        var seg = Seg(dayId, T0, T0.AddMinutes(30), Pause(T0.AddMinutes(1), T0.AddMinutes(2)));
        await db.Activity.UpsertSegmentAsync(seg);
        await db.Activity.DeleteSegmentAsync(seg.Id);
        Assert.Null(await db.Activity.GetSegmentAsync(seg.Id));
        await using var ctx = db.Factory.CreateDbContext();
        Assert.Equal(0, await ctx.Pauses.CountAsync());
    }

    [Fact]
    public async Task Snapshot_and_settings_roundtrip()
    {
        using var db = await TestDb.CreateAsync();
        Assert.Null(await db.Snapshots.LoadAsync());
        await db.Snapshots.SaveAsync(new TimerSnapshot { EngineJson = "{}", LastCheckpointUtc = T0, ExitedCleanly = true, ExitedAtUtc = T0 });
        await db.Snapshots.SaveAsync(new TimerSnapshot { EngineJson = "{\"a\":1}", LastCheckpointUtc = T0.AddSeconds(5) });
        var snap = await db.Snapshots.LoadAsync();
        Assert.Equal("{\"a\":1}", snap!.EngineJson);
        Assert.Equal(T0.AddSeconds(5), snap.LastCheckpointUtc);
        Assert.Null(snap.ExitedAtUtc);

        var s = await db.Settings.GetAsync();
        s.SoundVolume = 10;
        await db.Settings.SaveAsync(s);
        Assert.Equal(10, (await db.Settings.GetAsync()).SoundVolume);
    }

    // --- Inicializador / respaldos ---

    private static (string dir, AppPaths paths) TempPaths()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        return (dir, new AppPaths(dir, Path.Combine(dir, "standflow.db"), Path.Combine(dir, "logs"), false));
    }

    private static StandFlowDbContext FileContext(AppPaths p) =>
        new(new DbContextOptionsBuilder<StandFlowDbContext>().UseSqlite($"Data Source={p.DatabasePath};Pooling=False").Options);

    [Fact]
    public async Task No_backup_when_up_to_date()
    {
        var (dir, paths) = TempPaths();
        try
        {
            for (var i = 0; i < 2; i++)
            {
                await using var db = FileContext(paths);
                await DatabaseInitializer.InitializeAsync(db, paths, NullLogger.Instance);
            }
            Assert.Empty(Directory.GetFiles(dir, "*.bak-*"));
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Backup_created_before_pending_migration()
    {
        var (dir, paths) = TempPaths();
        try
        {
            await using (var c = new SqliteConnection($"Data Source={paths.DatabasePath};Pooling=False"))
            {
                await c.OpenAsync();
                var cmd = c.CreateCommand();
                cmd.CommandText = "CREATE TABLE Dummy (Id INTEGER PRIMARY KEY);";
                await cmd.ExecuteNonQueryAsync();
            }
            await using var db = FileContext(paths);
            await DatabaseInitializer.InitializeAsync(db, paths, NullLogger.Instance);
            Assert.Single(Directory.GetFiles(dir, "*.bak-*"));
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Backups_keep_three_most_recent()
    {
        var (dir, paths) = TempPaths();
        try
        {
            File.WriteAllText(paths.DatabasePath, "");
            await using (var c = new SqliteConnection($"Data Source={paths.DatabasePath};Pooling=False"))
            {
                await c.OpenAsync();
                var cmd = c.CreateCommand();
                cmd.CommandText = "CREATE TABLE Dummy (Id INTEGER PRIMARY KEY);";
                await cmd.ExecuteNonQueryAsync();
            }
            for (var i = 1; i <= 4; i++)
                File.WriteAllText($"{paths.DatabasePath}.bak-2020010100000{i}", "old");
            await using var db = FileContext(paths);
            await DatabaseInitializer.InitializeAsync(db, paths, NullLogger.Instance);
            var left = Directory.GetFiles(dir, "*.bak-*").Select(Path.GetFileName).OrderBy(x => x).ToList();
            Assert.Equal(3, left.Count);
            Assert.DoesNotContain(left, f => f!.EndsWith("20200101000001") || f.EndsWith("20200101000002"));
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(dir, true); }
    }
}
