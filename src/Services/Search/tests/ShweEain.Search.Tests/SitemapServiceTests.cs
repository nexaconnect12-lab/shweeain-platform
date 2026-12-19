using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

public sealed class SitemapServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    private static SitemapService Service(FakeSource source, int pageSize = 100) =>
        new(source, new SearchOptions { DefaultCountryCode = "SG", SitemapPageSize = pageSize }, new CursorAndServiceTests.ManualClock(Now));

    [Fact]
    public async Task Pages_are_counted_from_the_searchable_total()
    {
        var source = new FakeSource(250);
        var page = await Service(source).GetPageAsync(null, 2, CancellationToken.None);

        Assert.NotNull(page);
        Assert.Equal(3, page.PageCount);
        Assert.Equal(100, page.PageSize);
        Assert.Equal((200, 100, "SG", Now), source.LastList);
        Assert.Equal(50, page.Items.Count);
    }

    [Fact]
    public async Task An_empty_market_still_has_one_empty_page_and_pages_past_the_end_are_empty()
    {
        var source = new FakeSource(0);
        var first = await Service(source).GetPageAsync("SG", 0, CancellationToken.None);
        var past = await Service(new FakeSource(10)).GetPageAsync("SG", 5, CancellationToken.None);

        Assert.Equal(1, first!.PageCount);
        Assert.Empty(first.Items);
        Assert.Empty(past!.Items);
        Assert.Null(source.LastList);
    }

    [Theory]
    [InlineData("sg", 0)]
    [InlineData("SGP", 0)]
    [InlineData("SG", -1)]
    public async Task Invalid_country_or_page_is_refused(string country, int page)
    {
        Assert.Null(await Service(new FakeSource(1)).GetPageAsync(country, page, CancellationToken.None));
    }

    private sealed class FakeSource(long total) : ISitemapSource
    {
        public (int Offset, int Limit, string Country, DateTimeOffset AsOf)? LastList { get; private set; }

        public Task<long> CountAsync(string countryCode, DateTimeOffset asOf, CancellationToken cancellationToken) => Task.FromResult(total);

        public Task<IReadOnlyList<SitemapEntry>> ListAsync(string countryCode, DateTimeOffset asOf, int offset, int limit, CancellationToken cancellationToken)
        {
            LastList = (offset, limit, countryCode, asOf);
            var count = (int)Math.Clamp(total - offset, 0, limit);
            return Task.FromResult<IReadOnlyList<SitemapEntry>>([.. Enumerable.Range(0, count).Select(_ => new SitemapEntry(Guid.CreateVersion7(), asOf))]);
        }
    }
}
