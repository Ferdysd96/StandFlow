using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Time;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Infrastructure.Platform;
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

    /// <summary>Servicios de plataforma Windows. ISystemEventsSource debe resolverse en el hilo de UI.</summary>
    public static IServiceCollection AddStandFlowPlatform(this IServiceCollection services, string exePath)
    {
        services.AddSingleton<SystemClock>();
        services.AddSingleton<IClock>(sp => sp.GetRequiredService<SystemClock>());
        services.AddSingleton<ITimeZoneRefresher>(sp => sp.GetRequiredService<SystemClock>());
        services.AddSingleton<ITimerScheduler, ThreadingTimerScheduler>();
        services.AddSingleton<IIdleDetector, Win32IdleDetector>();
        services.AddSingleton<ISystemEventsSource, SystemEventsSource>();
        // Instalador/portable: clave Run. Microsoft Store (MSIX): tarea de inicio del manifiesto.
        services.AddSingleton<IAutoStartService>(_ => PackageIdentity.IsPackaged()
            ? new StartupTaskAutoStartService()
            : new RegistryAutoStartService(@"Software\Microsoft\Windows\CurrentVersion\Run", exePath));
        services.AddSingleton<INotificationService, ToastNotificationService>();
        services.AddSingleton<ISoundPlayer, WavSoundPlayer>();
        return services;
    }
}
