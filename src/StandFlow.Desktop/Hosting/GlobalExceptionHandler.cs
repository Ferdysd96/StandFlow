using System.Windows;
using System.Windows.Threading;

using StandFlow.Application.Sessions;
using StandFlow.Desktop.Resources;

using ILogger = Serilog.ILogger;

namespace StandFlow.Desktop.Hosting;

/// <summary>
/// Manejadores globales (§10): <see cref="Dispatcher.UnhandledException"/>, <see cref="AppDomain.UnhandledException"/>
/// y <see cref="TaskScheduler.UnobservedTaskException"/> → log + checkpoint + diálogo amable. La app sigue viva
/// salvo <see cref="OutOfMemoryException"/> o excepciones que terminan el proceso.
/// </summary>
public sealed class GlobalExceptionHandler
{
    private static readonly TimeSpan CheckpointWait = TimeSpan.FromSeconds(2);

    private readonly ILogger _log;
    private readonly string _logsDirectory;
    private SessionService? _session;
    private Dispatcher? _dispatcher;
    private int _dialogOpen;
    private int _fatalShown;

    public GlobalExceptionHandler(ILogger log, string logsDirectory)
    {
        _log = log;
        _logsDirectory = logsDirectory;
    }

    public void Register(System.Windows.Application app)
    {
        _dispatcher = app.Dispatcher;
        app.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>Habilita el checkpoint en los manejadores una vez inicializada la sesión.</summary>
    public void AttachSession(SessionService session) => Volatile.Write(ref _session, session);

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var fatal = e.Exception is OutOfMemoryException;
        _log.Error(e.Exception, "Excepción no controlada en el hilo de UI.");
        Checkpoint();
        e.Handled = !fatal;
        if (fatal) ShowFatalDialog();
        else ShowDialog(Strings.ErrorUnexpectedMessage);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _log.Fatal(e.ExceptionObject as Exception, "Excepción no controlada (termina: {Terminating}).", e.IsTerminating);
        Checkpoint();
        // El sink de archivo no usa búfer: lo registrado ya está en disco.
        if (e.IsTerminating) ShowFatalDialog();
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _log.Error(e.Exception, "Excepción no observada en una tarea.");
        e.SetObserved();
        Checkpoint();
        // Llega en el hilo del finalizador: el diálogo se muestra en el de UI.
        _dispatcher?.BeginInvoke(() => ShowDialog(Strings.ErrorUnexpectedMessage));
    }

    /// <summary>Checkpoint acotado: nunca bloquea más de <see cref="CheckpointWait"/>.</summary>
    private void Checkpoint()
    {
        if (Volatile.Read(ref _session) is not { } session) return;
        try
        {
            if (!Task.Run(session.CheckpointAsync).Wait(CheckpointWait))
                _log.Warning("El checkpoint tras la excepción no terminó a tiempo.");
        }
        catch (Exception ex)
        {
            _log.Error(ex, "No se pudo guardar el checkpoint tras la excepción.");
        }
    }

    /// <summary>El aviso de cierre se muestra una sola vez (OOM en UI seguido del AppDomain que termina).</summary>
    private void ShowFatalDialog()
    {
        if (Interlocked.Exchange(ref _fatalShown, 1) == 1) return;
        ShowDialog(Strings.ErrorFatalMessage);
    }

    /// <summary>Un único diálogo a la vez: una ráfaga de errores no apila ventanas.</summary>
    private void ShowDialog(string format)
    {
        if (Interlocked.Exchange(ref _dialogOpen, 1) == 1) return;
        try
        {
            MessageBox.Show(Strings.Format(format, _logsDirectory), Strings.AppName,
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            _log.Error(ex, "No se pudo mostrar el diálogo de error.");
        }
        finally
        {
            Volatile.Write(ref _dialogOpen, 0);
        }
    }
}
