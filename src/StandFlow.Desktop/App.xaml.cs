using System.Diagnostics;
using System.IO;
using System.Windows;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using StandFlow.Application.Abstractions;
using StandFlow.Application.Localization;
using StandFlow.Application.Monitoring;
using StandFlow.Application.Sessions;
using StandFlow.Application.Settings;
using StandFlow.Desktop.Hosting;
using StandFlow.Desktop.Resources;
using StandFlow.Desktop.Services;
using StandFlow.Desktop.Tray;
using StandFlow.Desktop.Views;
using StandFlow.Infrastructure;
using StandFlow.Infrastructure.Persistence;
using StandFlow.Infrastructure.Platform;

namespace StandFlow.Desktop;

/// <summary>
/// Arranque y salida de la aplicación: instancia única, host, base de datos, sesión, monitores, tema, ventana y
/// bandeja. Todo el estado de este tipo se toca solo en el hilo de UI.
/// </summary>
public partial class App : System.Windows.Application
{
    /// <summary>Espera máxima para guardar la sesión y liberar servicios al salir (no se bloquea el hilo de UI).</summary>
    private static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(5);

    /// <summary>La bienvenida se ve al menos este tiempo y se desvanece al cerrarse.</summary>
    private static readonly TimeSpan SplashMinimumVisible = TimeSpan.FromMilliseconds(1200);
    private static readonly TimeSpan SplashFade = TimeSpan.FromMilliseconds(350);

    private SingleInstanceGuard? _instance;
    private Serilog.Core.Logger? _rootLogger;
    private Serilog.ILogger? _log;
    private IHost? _host;
    private SessionService? _session;
    private AppLifetime? _lifetime;
    private MainWindow? _window;
    private NavigationService? _navigation;
    private TrayService? _tray;
    private bool _activateRequested;
    private Task? _exitTask;
    private SplashScreen? _splash;
    private DateTime _splashShownAt;
    private LanguageService? _language;
    private string _exePath = "";

    /// <summary>Espera máxima de una instancia reiniciada a que la anterior suelte la instancia única.</summary>
    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(15);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Primero se capturan las culturas de Windows; hasta leer el ajuste guardado se usa el idioma de Windows
        // (así también salen en el idioma correcto los avisos de error de arranque).
        _language = new LanguageService();
        _language.Apply(LocalizationService.Automatic);
        var options = StartupOptions.Parse(e.Args);
        var exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "StandFlow.exe");
        _exePath = exePath;

        if (options.Cleanup)
        {
            RunCleanup(exePath);
            Shutdown(0);
            return;
        }

        _instance = AcquireInstance(options.Restarted);
        if (_instance is null)
        {
            SingleInstanceGuard.SignalExisting();
            Shutdown(0);
            return;
        }

        // Bienvenida con el logo mientras se abre la base de datos (no con --minimized: el arranque con Windows
        // no debe mostrar nada).
        if (!options.Minimized) ShowSplash();

        AppPaths paths;
        GlobalExceptionHandler errors;
        try
        {
            paths = AppPaths.Resolve(AppContext.BaseDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            _rootLogger = AppHostBuilder.CreateLogger(paths);
            _log = _rootLogger.ForContext("SourceContext", "StandFlow.App");
            errors = new GlobalExceptionHandler(_rootLogger.ForContext<GlobalExceptionHandler>(), paths.LogsDirectory);
            errors.Register(this);
        }
        catch (Exception ex)
        {
            // Sin logger todavía: solo queda avisar.
            CloseSplash(TimeSpan.Zero);
            MessageBox.Show(Strings.Format(Strings.ErrorStartupMessage, ex.Message), Strings.AppName,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _log.Information("StandFlow {Version} iniciando (portable: {Portable}, minimizado: {Minimized}).",
            typeof(App).Assembly.GetName().Version, paths.IsPortable, options.Minimized);

        IServiceProvider services;
        try
        {
            _host = AppHostBuilder.Build(paths, exePath, _rootLogger, _language!);
            services = _host.Services;

            // Resolución anticipada (arranque en frío por un toast): SessionService se suscribe a las activaciones
            // al construirse y las retiene hasta terminar InitializeAsync; la UI atiende solo "abrir".
            _session = services.GetRequiredService<SessionService>();
            services.GetRequiredService<INotificationService>().Activated += OnNotificationActivated;

            await InitializeDatabaseAsync(services, paths);
            var storedLanguage = await ReadStoredLanguageAsync(services);
            // Se aplica aquí, en el cuerpo de OnStartup y no dentro de un método async anidado: CurrentCulture y
            // CurrentUICulture viajan con el ExecutionContext, y lo fijado en un async hijo se pierde al volver.
            _language!.Apply(storedLanguage);
            var session = _session;
            await Task.Run(() => session.InitializeAsync());
            errors.AttachSession(session);
        }
        catch (Exception ex)
        {
            _log.Fatal(ex, "No se pudo abrir la base de datos o restaurar la sesión.");
            CloseSplash(TimeSpan.Zero);
            MessageBox.Show(Strings.Format(Strings.ErrorDatabaseMessage, paths.LogsDirectory), Strings.AppName,
                MessageBoxButton.OK, MessageBoxImage.Error);
            await DisposeHostAsync();
            Shutdown(1);
            return;
        }

        try
        {
            StartShell(services, options);
            await Task.Delay(SplashMinimumRemaining());
            CloseSplash(SplashFade);
        }
        catch (Exception ex)
        {
            _log.Fatal(ex, "No se pudo iniciar la interfaz.");
            CloseSplash(TimeSpan.Zero);
            MessageBox.Show(Strings.Format(Strings.ErrorFatalMessage, paths.LogsDirectory), Strings.AppName,
                MessageBoxButton.OK, MessageBoxImage.Error);
            await ExitAsync(exitCode: 1);
        }
    }

    /// <summary>
    /// Toma la instancia única. Tras un reinicio pedido desde Configuración, reintenta hasta que la instancia
    /// anterior termine de salir.
    /// </summary>
    private SingleInstanceGuard? AcquireInstance(bool waitForPrevious)
    {
        var deadline = DateTime.UtcNow + RestartWait;
        while (true)
        {
            var guard = SingleInstanceGuard.TryAcquire(() => Dispatcher.BeginInvoke(OnActivateRequested));
            if (guard is not null || !waitForPrevious || DateTime.UtcNow >= deadline) return guard;
            Thread.Sleep(200);
        }
    }

    private void ShowSplash()
    {
        try
        {
            _splash = new SplashScreen("Resources/Assets/splash.png");
            _splash.Show(autoClose: false, topMost: true);
            _splashShownAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            // La bienvenida es decorativa: si falla, la app abre igual.
            _splash = null;
            _log?.Warning(ex, "No se pudo mostrar la pantalla de bienvenida.");
        }
    }

    /// <summary>Tiempo que falta para que la bienvenida haya estado visible el mínimo (evita un parpadeo).</summary>
    private TimeSpan SplashMinimumRemaining()
    {
        if (_splash is null) return TimeSpan.Zero;
        var remaining = SplashMinimumVisible - (DateTime.UtcNow - _splashShownAt);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private void CloseSplash(TimeSpan fade)
    {
        var splash = _splash;
        _splash = null;
        splash?.Close(fade);
    }

    private static void RunCleanup(string exePath)
    {
        using var provider = new ServiceCollection().AddStandFlowPlatform(exePath).BuildServiceProvider();
        PlatformCleanup.Run(provider.GetRequiredService<IAutoStartService>());
    }

    private static async Task InitializeDatabaseAsync(IServiceProvider services, AppPaths paths)
    {
        var factory = services.GetRequiredService<IDbContextFactory<StandFlowDbContext>>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("StandFlow.Database");
        await Task.Run(async () =>
        {
            await using var db = await factory.CreateDbContextAsync();
            await DatabaseInitializer.InitializeAsync(db, paths, logger);
        });
    }

    /// <summary>
    /// Lee el idioma guardado ("" = Windows; null si no se pudo leer). Solo lee: aplicarlo es cosa de OnStartup,
    /// porque la cultura fijada dentro de un método async no es visible para quien lo espera.
    /// </summary>
    private async Task<string?> ReadStoredLanguageAsync(IServiceProvider services)
    {
        try
        {
            var stored = await Task.Run(() => services.GetRequiredService<ISettingsRepository>().GetAsync());
            return stored.Language;
        }
        catch (Exception ex)
        {
            _log?.Warning(ex, "No se pudo leer el idioma guardado: se usa el de Windows.");
            return null;
        }
    }

    /// <summary>En el hilo de UI: eventos del sistema, ventana, tema, monitores y bandeja.</summary>
    private void StartShell(IServiceProvider services, StartupOptions options)
    {
        _language!.ConfigureWpf();
        var session = _session!;

        // SystemEvents usa la bomba de mensajes del hilo que crea la fuente: debe ser el de UI.
        _ = services.GetRequiredService<ISystemEventsSource>();

        _lifetime = services.GetRequiredService<AppLifetime>();
        _lifetime.SetExitHandler(() => ExitAsync());
        _lifetime.SetRestartHandler(RestartAsync);
        _window = services.GetRequiredService<MainWindow>();
        _navigation = services.GetRequiredService<NavigationService>();

        var theme = services.GetRequiredService<ThemeService>();
        var ui = services.GetRequiredService<UiDispatcher>();
        theme.Apply(session.Settings.Theme);
        services.GetRequiredService<SettingsService>().Changed += (_, s) => ui.Post(() => theme.Apply(s.Theme));

        services.GetRequiredService<IdleMonitor>().Start();
        services.GetRequiredService<SystemEventsBridge>().Start();
        services.GetRequiredService<WorkdayGuard>().Start(appJustStarted: true);

        _tray = services.GetRequiredService<TrayService>();
        _tray.Show();

        if (!options.Minimized || _activateRequested) _navigation.ShowWindow();
        _log!.Information("StandFlow listo.");
    }

    private void OnNotificationActivated(object? sender, NotificationActivation a)
    {
        // El resto de acciones las atiende SessionService.
        if (a.Action == NotificationAction.Open) Dispatcher.BeginInvoke(OnActivateRequested);
    }

    /// <summary>Segunda instancia o toast "abrir": muestra la ventana (o lo hará al terminar el arranque).</summary>
    private void OnActivateRequested()
    {
        if (_exitTask is not null) return;
        if (_navigation is null)
        {
            _activateRequested = true;
            return;
        }

        _navigation.ShowWindow();
    }

    /// <summary>"Salir" (§6): guarda la sesión, libera monitores, host y bandeja, y termina. Idempotente.</summary>
    private Task ExitAsync(int exitCode = 0) => _exitTask ??= ExitCoreAsync(exitCode);

    /// <summary>"Reiniciar ahora": lanza una instancia nueva (espera la salida de esta) y sale guardando la sesión.</summary>
    private Task RestartAsync()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_exePath, "--restarted") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _log?.Error(ex, "No se pudo lanzar la nueva instancia para reiniciar.");
            return Task.CompletedTask;
        }

        return ExitAsync();
    }

    private async Task ExitCoreAsync(int exitCode)
    {
        _lifetime?.MarkExiting();
        _log?.Information("Saliendo de StandFlow.");
        _window?.Hide();

        if (_session is { } session)
        {
            try
            {
                await Task.Run(session.ExitAsync).WaitAsync(ExitWait);
            }
            catch (TimeoutException)
            {
                _log?.Warning("Guardar la sesión al salir no terminó en {Seconds} s.", ExitWait.TotalSeconds);
            }
            catch (Exception ex)
            {
                _log?.Error(ex, "Error al guardar la sesión al salir.");
            }
        }

        if (_host is not null)
        {
            DisposeQuietly(_host.Services.GetService<IdleMonitor>);
            DisposeQuietly(_host.Services.GetService<SystemEventsBridge>);
            DisposeQuietly(_host.Services.GetService<WorkdayGuard>);
        }

        DisposeQuietly(() => _tray);
        await DisposeHostAsync();
        Shutdown(exitCode);
    }

    private void DisposeQuietly(Func<IDisposable?> get)
    {
        try
        {
            get()?.Dispose();
        }
        catch (Exception ex)
        {
            _log?.Error(ex, "Error al liberar un servicio.");
        }
    }

    private async Task DisposeHostAsync()
    {
        if (_host is not IAsyncDisposable host) return;
        _host = null;
        try
        {
            await host.DisposeAsync().AsTask().WaitAsync(ExitWait);
        }
        catch (Exception ex)
        {
            _log?.Error(ex, "Error al liberar el host.");
        }
    }

    /// <summary>Cierre de sesión o apagado de Windows: se guarda la sesión como salida voluntaria (acotado).</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        _lifetime?.MarkExiting();
        _log?.Information("Windows está cerrando la sesión ({Reason}).", e.ReasonSessionEnding);
        if (_session is not { } session || _exitTask is not null) return;
        try
        {
            if (!Task.Run(session.ExitAsync).Wait(ExitWait))
                _log?.Warning("Guardar la sesión al cerrar Windows no terminó a tiempo.");
        }
        catch (Exception ex)
        {
            _log?.Error(ex, "Error al guardar la sesión al cerrar Windows.");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _instance?.Dispose();
        _log?.Information("StandFlow terminó (código {Code}).", e.ApplicationExitCode);
        _rootLogger?.Dispose();
        base.OnExit(e);
    }
}
