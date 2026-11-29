using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Serilog;
using Serilog.Events;

using StandFlow.Application.History;
using StandFlow.Application.Monitoring;
using StandFlow.Application.Profiles;
using StandFlow.Application.Sessions;
using StandFlow.Application.Settings;
using StandFlow.Application.Statistics;
using StandFlow.Desktop.Services;
using StandFlow.Desktop.Tray;
using StandFlow.Desktop.ViewModels;
using StandFlow.Desktop.Views;
using StandFlow.Desktop.Views.Pages;
using StandFlow.Infrastructure;

namespace StandFlow.Desktop.Hosting;

/// <summary>Construcción del host: Serilog a archivo (§10) y registro de servicios.</summary>
public static class AppHostBuilder
{
    private const long MaxLogFileBytes = 10L * 1024 * 1024;
    private const int RetainedLogFiles = 14;

    /// <summary>Logger de archivo <c>logs/standflow-.log</c>: rotación diaria, 14 archivos, 10 MB máx.</summary>
    public static Serilog.Core.Logger CreateLogger(AppPaths paths) => new LoggerConfiguration()
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .WriteTo.File(
            Path.Combine(paths.LogsDirectory, "standflow-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: RetainedLogFiles,
            fileSizeLimitBytes: MaxLogFileBytes,
            rollOnFileSizeLimit: true,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
        .CreateLogger();

    public static IHost Build(AppPaths paths, string exePath, Serilog.ILogger logger, LanguageService language)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = AppContext.BaseDirectory,
        });

        var services = builder.Services;
        services.AddLogging();
        services.AddSerilog(logger, dispose: false);
        services.AddSingleton(language);

        services.AddStandFlowInfrastructure(paths);
        services.AddStandFlowPlatform(exePath);

        // Aplicación: singletons.
        services.AddSingleton<SettingsGate>();
        services.AddSingleton<SessionService>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<ProfileService>();
        services.AddSingleton<HistoryService>();
        services.AddSingleton<StatisticsService>();
        services.AddSingleton<IdleMonitor>();
        services.AddSingleton<SystemEventsBridge>();
        services.AddSingleton<WorkdayGuard>();

        // Shell de escritorio.
        services.AddSingleton<AppLifetime>();
        services.AddSingleton<UiDispatcher>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<Wpf.Ui.ISnackbarService, Wpf.Ui.SnackbarService>();
        services.AddSingleton<MainWindow>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<TrayViewModel>();
        services.AddSingleton<TrayService>();

        // ViewModels: transient salvo Dashboard (y Tray, arriba) singleton.
        services.AddSingleton<DashboardViewModel>();
        services.AddTransient<RoutinesViewModel>();
        services.AddTransient<StatisticsViewModel>();
        services.AddTransient<HistoryViewModel>();
        services.AddTransient<SettingsViewModel>();

        // Páginas: las resuelve NavigationView mediante el proveedor de servicios.
        services.AddTransient<DashboardPage>();
        services.AddTransient<RoutinesPage>();
        services.AddTransient<StatisticsPage>();
        services.AddTransient<HistoryPage>();
        services.AddTransient<SettingsPage>();

        return builder.Build();
    }
}
