namespace StandFlow.Desktop.Hosting;

/// <summary>Punto único para pedir "Salir" desde la bandeja o al cerrar la ventana sin minimizar a bandeja.</summary>
public sealed class AppLifetime
{
    private Func<Task>? _exit;

    /// <summary>True desde que empezó la salida: la ventana ya no debe cancelar su cierre.</summary>
    public bool IsExiting { get; private set; }

    internal void SetExitHandler(Func<Task> exit) => _exit = exit;

    internal void MarkExiting() => IsExiting = true;

    public Task RequestExitAsync() => _exit?.Invoke() ?? Task.CompletedTask;
}
