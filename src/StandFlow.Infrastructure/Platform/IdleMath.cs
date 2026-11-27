namespace StandFlow.Infrastructure.Platform;

public static class IdleMath
{
    /// <summary>Convierte el tick (ms, 32 bits con wrap) del último input a UTC.</summary>
    public static DateTimeOffset ToUtc(uint lastInputTick, uint nowTick, DateTimeOffset nowUtc)
        => nowUtc - TimeSpan.FromMilliseconds(unchecked(nowTick - lastInputTick));
}
