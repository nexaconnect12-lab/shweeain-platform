using ShweEain.Core.Api.Admin;

namespace ShweEain.Core.Api.Tests;

/// <summary>The periods of the statistics page (ADR-0024): complete days only, and only what is offered.</summary>
public sealed class StatisticsPeriodTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    [Theory]
    [InlineData("7d", "2026-12-18", "2026-12-24")]
    [InlineData("30d", "2026-11-25", "2026-12-24")]
    [InlineData("2026-12", "2026-12-01", "2026-12-24")]
    [InlineData("2026-02", "2026-02-01", "2026-02-28")]
    [InlineData("2025-12", "2025-12-01", "2025-12-31")]
    public void An_offered_period_ends_yesterday_at_the_latest(string period, string from, string to) =>
        Assert.Equal((DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)),
            StatisticsPeriod.Parse(period, Today, StatisticsPeriod.Months(Today, 13)));

    [Theory]
    [InlineData("2025-11")]
    [InlineData("2027-01")]
    [InlineData("2026-13")]
    [InlineData("90d")]
    [InlineData("")]
    public void Anything_else_is_refused(string period) => Assert.Null(StatisticsPeriod.Parse(period, Today, StatisticsPeriod.Months(Today, 13)));

    [Fact]
    public void A_month_is_offered_after_its_first_complete_day()
    {
        Assert.Equal(13, StatisticsPeriod.Months(Today, 13).Count);
        Assert.Equal("2026-12", StatisticsPeriod.Months(new DateOnly(2027, 1, 1), 13)[0]);
        Assert.Equal("2027-01", StatisticsPeriod.Months(new DateOnly(2027, 1, 2), 13)[0]);
    }
}
