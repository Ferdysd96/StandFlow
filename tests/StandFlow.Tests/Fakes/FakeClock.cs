using StandFlow.Domain.Time;

namespace StandFlow.Tests.Fakes;

public static class TestZones
{
    public static readonly TimeZoneInfo Minus3 =
        TimeZoneInfo.CreateCustomTimeZone("T-03", TimeSpan.FromHours(-3), "T-03", "T-03");
}

/// <summary>Reloj controlable. Monotónico en ticks de 100 ns.</summary>
public sealed class FakeClock : IClock
{
    private DateTimeOffset _utc;
    private long _mono;

    public FakeClock(DateTimeOffset startUtc, TimeZoneInfo zone)
    {
        _utc = startUtc.ToUniversalTime();
        LocalZone = zone;
    }

    public DateTimeOffset UtcNow => _utc;
    public long MonotonicTimestamp => _mono;
    public TimeZoneInfo LocalZone { get; set; }

    public TimeSpan Between(long from, long to) => TimeSpan.FromTicks(to - from);

    /// <summary>Avanza pared y monotónico.</summary>
    public void Advance(TimeSpan d) { _utc += d; _mono += d.Ticks; }

    /// <summary>Salto de reloj de pared (NTP, cambio manual); el monotónico no cambia.</summary>
    public void JumpWall(TimeSpan d) => _utc += d;

    /// <summary>Suspensión: la pared siempre avanza; el monotónico solo si la plataforma lo incluye.</summary>
    public void Sleep(TimeSpan d, bool monotonicIncludesSleep)
    {
        _utc += d;
        if (monotonicIncludesSleep) _mono += d.Ticks;
    }
}
