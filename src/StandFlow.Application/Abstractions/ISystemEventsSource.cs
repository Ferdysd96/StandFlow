namespace StandFlow.Application.Abstractions;

/// <summary>Eventos de sesión y energía del sistema. Los eventos pueden dispararse en cualquier hilo.</summary>
public interface ISystemEventsSource : IDisposable
{
    event EventHandler? SessionLocked;
    event EventHandler? SessionUnlocked;
    event EventHandler? Suspending;
    event EventHandler? Resumed;
    event EventHandler? TimeChanged;
}
