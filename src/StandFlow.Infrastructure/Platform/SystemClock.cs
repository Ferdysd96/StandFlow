using System.Diagnostics;
using StandFlow.Application.Abstractions;
using StandFlow.Domain.Time;

namespace StandFlow.Infrastructure.Platform;

public sealed class SystemClock : IClock, ITimeZoneRefresher
{
    private TimeZoneInfo _local = TimeZoneInfo.Local;

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    public long MonotonicTimestamp => (long)(Stopwatch.GetTimestamp() * (10_000_000.0 / Stopwatch.Frequency));

    public TimeSpan Between(long from, long to) => TimeSpan.FromTicks(to - from);

    public TimeZoneInfo LocalZone => Volatile.Read(ref _local);

    /// <summary>Llamar cuando el sistema notifica un cambio de hora o zona horaria.</summary>
    public void OnTimeChanged()
    {
        TimeZoneInfo.ClearCachedData();
        Volatile.Write(ref _local, TimeZoneInfo.Local);
    }

    void ITimeZoneRefresher.Refresh() => OnTimeChanged();
}
