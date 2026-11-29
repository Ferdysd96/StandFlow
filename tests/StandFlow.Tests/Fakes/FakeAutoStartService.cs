using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

internal sealed class FakeAutoStartService : IAutoStartService
{
    /// <summary>Estado "real" del registro. Arranca activado, como el valor por defecto de la configuración.</summary>
    public bool Enabled { get; set; } = true;
    public int SetCalls { get; private set; }
    public bool ThrowOnSet { get; set; }
    public bool ThrowOnRead { get; set; }

    public bool IsEnabled() => ThrowOnRead ? throw new InvalidOperationException("lectura simulada") : Enabled;

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        SetCalls++;
        if (ThrowOnSet) throw new InvalidOperationException("fallo simulado");
    }
}
