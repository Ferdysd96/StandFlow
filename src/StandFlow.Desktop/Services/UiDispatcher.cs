using System.Windows.Threading;

namespace StandFlow.Desktop.Services;

/// <summary>
/// Pasa trabajo al hilo de UI con <see cref="Dispatcher.BeginInvoke(Delegate, object[])"/>, nunca con Invoke:
/// <c>SessionService.Changed</c> puede dispararse desde un hilo que el de UI espera (p. ej. la suspensión).
/// </summary>
public sealed class UiDispatcher
{
    private readonly Dispatcher _dispatcher = System.Windows.Application.Current.Dispatcher;

    public void Post(Action a)
    {
        if (_dispatcher.HasShutdownStarted) return;
        _dispatcher.BeginInvoke(a);
    }
}
