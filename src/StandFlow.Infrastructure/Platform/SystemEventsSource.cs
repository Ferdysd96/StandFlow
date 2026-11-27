using Microsoft.Win32;
using StandFlow.Application.Abstractions;

namespace StandFlow.Infrastructure.Platform;

/// <summary>
/// Envuelve <see cref="SystemEvents"/>. Construir en el hilo de UI (WPF) para que use su bomba de mensajes;
/// si no existe una, SystemEvents crea su propio hilo con ventana oculta. Los eventos llegan en ese hilo.
/// Dispose desuscribe todos los manejadores.
/// </summary>
public sealed class SystemEventsSource : ISystemEventsSource
{
    private int _disposed;

    public event EventHandler? SessionLocked;
    public event EventHandler? SessionUnlocked;
    public event EventHandler? Suspending;
    public event EventHandler? Resumed;
    public event EventHandler? TimeChanged;

    public SystemEventsSource()
    {
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.TimeChanged += OnTimeChanged;
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock: SessionLocked?.Invoke(this, EventArgs.Empty); break;
            case SessionSwitchReason.SessionUnlock: SessionUnlocked?.Invoke(this, EventArgs.Empty); break;
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend: Suspending?.Invoke(this, EventArgs.Empty); break;
            case PowerModes.Resume: Resumed?.Invoke(this, EventArgs.Empty); break;
        }
    }

    private void OnTimeChanged(object? sender, EventArgs e) => TimeChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.TimeChanged -= OnTimeChanged;
    }
}
