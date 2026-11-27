using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace StandFlow.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    private const int BackupsToKeep = 3;

    public static async Task InitializeAsync(StandFlowDbContext db, AppPaths paths, ILogger log, CancellationToken ct = default)
    {
        Directory.CreateDirectory(paths.DataDirectory);

        var existing = File.Exists(paths.DatabasePath) && new FileInfo(paths.DatabasePath).Length > 0;
        if (existing)
        {
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count > 0)
            {
                await db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE);", ct);
                var backup = $"{paths.DatabasePath}.bak-{DateTime.Now:yyyyMMddHHmmss}";
                File.Copy(paths.DatabasePath, backup, overwrite: true);
                log.LogInformation("Respaldo de base de datos creado en {Backup} antes de aplicar {Count} migración(es).", backup, pending.Count);
                PruneBackups(paths, log);
            }
        }

        await db.Database.MigrateAsync(ct);
    }

    private static void PruneBackups(AppPaths paths, ILogger log)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(paths.DatabasePath))!;
        var pattern = Path.GetFileName(paths.DatabasePath) + ".bak-*";
        var old = Directory.GetFiles(dir, pattern)
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
            .Skip(BackupsToKeep);
        foreach (var f in old)
        {
            try { File.Delete(f); }
            catch (IOException ex) { log.LogWarning(ex, "No se pudo eliminar el respaldo antiguo {File}.", f); }
        }
    }
}
