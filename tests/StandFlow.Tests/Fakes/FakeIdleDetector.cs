using StandFlow.Application.Abstractions;

namespace StandFlow.Tests.Fakes;

/// <summary>Último input controlable; null = el usuario está activo (último input = ahora).</summary>
public sealed class FakeIdleDetector(FakeClock clock) : IIdleDetector
{
    public DateTimeOffset? LastInputUtc { get; set; }

    /// <summary>Veces que se consultó (para comprobar que no hay polling cuando no aplica).</summary>
    public int Calls { get; private set; }

    public DateTimeOffset GetLastInputUtc()
    {
        Calls++;
        return LastInputUtc ?? clock.UtcNow;
    }
}
