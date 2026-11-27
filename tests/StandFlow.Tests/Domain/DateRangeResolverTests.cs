using StandFlow.Domain.Policies;

namespace StandFlow.Tests.Domain;

public class DateRangeResolverTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);

    [Theory]
    [InlineData(StatsPeriod.Today, "2026-11-26", "2026-11-26")]
    [InlineData(StatsPeriod.Yesterday, "2026-11-25", "2026-11-25")]
    [InlineData(StatsPeriod.ThisWeek, "2026-11-23", "2026-11-26")]
    [InlineData(StatsPeriod.PreviousWeek, "2026-11-16", "2026-11-22")]
    [InlineData(StatsPeriod.ThisMonth, "2026-11-01", "2026-11-26")]
    [InlineData(StatsPeriod.PreviousMonth, "2026-10-01", "2026-10-31")]
    public void Resolves_periods(StatsPeriod p, string from, string to)
        => Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(to)), DateRangeResolver.Resolve(p, Today));

    [Fact]
    public void ThisWeek_on_sunday_starts_previous_monday()
        => Assert.Equal((new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29)),
            DateRangeResolver.Resolve(StatsPeriod.ThisWeek, new DateOnly(2026, 11, 29)));

    [Fact]
    public void PreviousMonth_in_january_is_december_of_previous_year()
        => Assert.Equal((new DateOnly(2025, 12, 1), new DateOnly(2025, 12, 31)),
            DateRangeResolver.Resolve(StatsPeriod.PreviousMonth, new DateOnly(2026, 1, 15)));

    [Fact]
    public void Custom_returns_given_range()
        => Assert.Equal((new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 9)),
            DateRangeResolver.Resolve(StatsPeriod.Custom, Today, new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 9)));

    [Fact]
    public void Custom_with_from_after_to_throws()
        => Assert.Throws<ArgumentException>(() =>
            DateRangeResolver.Resolve(StatsPeriod.Custom, Today, new DateOnly(2026, 10, 9), new DateOnly(2026, 10, 5)));
}
