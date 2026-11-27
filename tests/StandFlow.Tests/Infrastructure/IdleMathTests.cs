using StandFlow.Infrastructure.Platform;

namespace StandFlow.Tests.Infrastructure;

public class IdleMathTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void IdleMath_simple()
        => Assert.Equal(Now.AddSeconds(-6), IdleMath.ToUtc(4_000, 10_000, Now));

    [Fact]
    public void IdleMath_wrap()
        => Assert.Equal(Now.AddSeconds(-2), IdleMath.ToUtc(uint.MaxValue - 999, 1_000, Now));
}
