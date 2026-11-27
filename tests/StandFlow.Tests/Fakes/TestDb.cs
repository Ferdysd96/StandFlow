using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Infrastructure.Persistence.Repositories;

namespace StandFlow.Tests.Fakes;

/// <summary>SQLite en memoria con una conexión abierta compartida por todos los contextos.</summary>
internal sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    public IDbContextFactory<StandFlowDbContext> Factory { get; }

    private TestDb()
    {
        _connection.Open();
        Factory = new OptionsFactory(new DbContextOptionsBuilder<StandFlowDbContext>().UseSqlite(_connection).Options);
    }

    public static async Task<TestDb> CreateAsync()
    {
        var db = new TestDb();
        await using var ctx = db.Factory.CreateDbContext();
        await ctx.Database.MigrateAsync();
        return db;
    }

    public ActivityRepository Activity => new(Factory);
    public ProfileRepository Profiles => new(Factory);
    public SettingsRepository Settings => new(Factory);
    public SnapshotRepository Snapshots => new(Factory);

    public void Dispose() => _connection.Dispose();

    private sealed class OptionsFactory(DbContextOptions<StandFlowDbContext> options) : IDbContextFactory<StandFlowDbContext>
    {
        public StandFlowDbContext CreateDbContext() => new(options);
    }
}
