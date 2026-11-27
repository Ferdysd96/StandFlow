namespace StandFlow.Domain.Time;

public interface IClock
{
    DateTimeOffset UtcNow { get; }

    /// <summary>Marca monotónica (ticks de 100 ns) inmune a saltos del reloj de pared.</summary>
    long MonotonicTimestamp { get; }

    TimeSpan Between(long from, long to);

    TimeZoneInfo LocalZone { get; }
}
