using StandFlow.Domain.Entities;

namespace StandFlow.Application.Settings;

/// <summary>
/// Puerta compartida (singleton) que serializa toda escritura de la fila de configuración entre
/// <see cref="SettingsService"/> y <c>ProfileService</c>, y centraliza el aviso de cambios.
/// </summary>
public sealed class SettingsGate
{
    internal SemaphoreSlim Semaphore { get; } = new(1, 1);

    public event EventHandler<UserSettings>? Changed;

    internal void Raise(object sender, UserSettings s) => Changed?.Invoke(sender, s);
}
