namespace StandFlow.Desktop.Hosting;

/// <summary>Punto único para pedir "Salir" o "Reiniciar" desde la bandeja o la interfaz.</summary>
public sealed class AppLifetime
{
    private Func<Task>? _exit;
    private Func<Task>? _restart;

    /// <summary>True desde que empezó la salida: la ventana ya no debe cancelar su cierre.</summary>
    public bool IsExiting { get; private set; }

    internal void SetExitHandler(Func<Task> exit) => _exit = exit;

    internal void SetRestartHandler(Func<Task> restart) => _restart = restart;

    internal void MarkExiting() => IsExiting = true;

    public Task RequestExitAsync() => _exit?.Invoke() ?? Task.CompletedTask;

    public Task RequestRestartAsync() => _restart?.Invoke() ?? Task.CompletedTask;
}
