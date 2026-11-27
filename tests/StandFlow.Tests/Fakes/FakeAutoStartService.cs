using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

internal sealed class FakeAutoStartService : IAutoStartService
{
    public bool Enabled { get; private set; }
    public int SetCalls { get; private set; }
    public bool ThrowOnSet { get; set; }

    public bool IsEnabled() => Enabled;

    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        SetCalls++;
        if (ThrowOnSet) throw new InvalidOperationException("fallo simulado");
    }
}
