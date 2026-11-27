using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StandFlow.Application.Abstractions;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Infrastructure.Persistence.Repositories;

namespace StandFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddStandFlowInfrastructure(this IServiceCollection services, AppPaths paths)
    {
        services.AddSingleton(paths);
        services.AddDbContextFactory<StandFlowDbContext>(o =>
            o.UseSqlite($"Data Source={paths.DatabasePath}").AddInterceptors(new WalConnectionInterceptor()));
        services.AddSingleton<IProfileRepository, ProfileRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IActivityRepository, ActivityRepository>();
        services.AddSingleton<ISnapshotRepository, SnapshotRepository>();
        return services;
    }
}
