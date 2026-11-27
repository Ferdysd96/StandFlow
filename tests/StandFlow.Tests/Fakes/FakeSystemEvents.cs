using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

public sealed class FakeSystemEvents : ISystemEventsSource
{
    public event EventHandler? SessionLocked;
    public event EventHandler? SessionUnlocked;
    public event EventHandler? Suspending;
    public event EventHandler? Resumed;
    public event EventHandler? TimeChanged;

    public bool HasSubscribers =>
        SessionLocked is not null || SessionUnlocked is not null || Suspending is not null
        || Resumed is not null || TimeChanged is not null;

    public void Lock() => SessionLocked?.Invoke(this, EventArgs.Empty);
    public void Unlock() => SessionUnlocked?.Invoke(this, EventArgs.Empty);
    public void Suspend() => Suspending?.Invoke(this, EventArgs.Empty);
    public void Resume() => Resumed?.Invoke(this, EventArgs.Empty);
    public void ChangeTime() => TimeChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose() { }
}

/// <summary>Registra cada refresco de zona horaria; <see cref="OnRefresh"/> permite simular el cambio de zona.</summary>
public sealed class FakeTimeZoneRefresher : ITimeZoneRefresher
{
    public int Calls { get; private set; }
    public Action? OnRefresh { get; set; }

    public void Refresh()
    {
        Calls++;
        OnRefresh?.Invoke();
    }
}
