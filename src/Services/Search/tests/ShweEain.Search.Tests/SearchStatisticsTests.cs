using System.Security.Cryptography;
using ShweEain.Search.Application;

namespace ShweEain.Search.Tests;

/// <summary>What a search leaves behind in the anonymous counts (ADR-0024).</summary>
public sealed class SearchStatisticsTests
{
    private static readonly SearchOptions Search = new() { DefaultCountryCode = "SG" };
    private static readonly int[] Stations = [7, 7, 3];
    private static readonly string[] Lines = ["ewl"];
    private static readonly int[] Areas = [12];
    private readonly Clock _clock = new() { Now = new DateTimeOffset(2026, 12, 17, 16, 30, 0, TimeSpan.Zero) }; // 00:30 on the 18th in Singapore
    private readonly SearchStatisticsOptions _options = new();
    private readonly Store _store = new();

    private SearchStatisticsRecorder Recorder() => new(_options, Search, _clock);

    private static SearchFilter Normal(SearchFilter filter) => SearchFilterValidator.Normalize(filter, Search);

    [Fact]
    public void A_search_leaves_only_its_day_its_places_and_whether_it_found_anything()
    {
        var recorder = Recorder();
        recorder.Record(Normal(new SearchFilter
        {
            Keywords = "near my office",
            ViewerId = Guid.CreateVersion7(),
            Location = new LocationFilter { Stations = Stations, Lines = Lines, Areas = Areas, PostalCode = "990002" },
        }), found: false);

        var day = new DateOnly(2026, 12, 18);
        Assert.Equal(
            [
                new(day, "SG", "area", "12", 1), new(day, "SG", "line", "EWL", 1), new(day, "SG", "no_result", "", 1),
                new(day, "SG", "station", "3", 1), new(day, "SG", "station", "7", 1), new(day, "SG", "total", "", 1),
            ],
            recorder.Drain().OrderBy(d => d.Kind, StringComparer.Ordinal).ThenBy(d => d.Place, StringComparer.Ordinal));
        Assert.Empty(recorder.Drain());
    }

    [Fact]
    public void Opening_the_list_without_a_filter_is_not_a_search()
    {
        var recorder = Recorder();
        recorder.Record(Normal(new SearchFilter()), found: true);
        recorder.Record(Normal(new SearchFilter { Sort = SearchValues.BestMatch, ViewerId = Guid.CreateVersion7(), Location = new LocationFilter(), Price = new PriceFilter { Basis = "per_room" } }), found: true);
        Assert.Empty(recorder.Drain());

        recorder.Record(Normal(new SearchFilter { NoAgentFee = true }), found: true);
        Assert.Equal("total", Assert.Single(recorder.Drain()).Kind);
    }

    [Fact]
    public void Counts_put_back_are_added_and_memory_is_bounded()
    {
        _options.MaxPending = 2;
        var recorder = Recorder();
        var day = new DateOnly(2026, 12, 18);
        recorder.Restore([new(day, "SG", "total", "", 5), new(day, "SG", "station", "3", 5), new(day, "SG", "station", "4", 5)]);
        recorder.Record(Normal(new SearchFilter { Location = new LocationFilter { Stations = [3] } }), found: true);
        Assert.Equal([6, 6], recorder.Drain().Select(d => d.Searches));
    }

    [Fact]
    public async Task Only_the_first_page_of_a_valid_counted_search_counts()
    {
        var recorder = Recorder();
        var service = new SearchService(new FakeModel(), Search, new SearchCursorProtector(RandomNumberGenerator.GetBytes(32)), _clock, recorder);
        var filter = new SearchFilter { NoDeposit = true };
        var first = await service.SearchAsync(filter, null, null, CancellationToken.None);
        await service.SearchAsync(filter, first.Page!.NextCursor, null, CancellationToken.None);
        await service.SearchAsync(filter, null, null, CancellationToken.None, counted: false);
        await service.SearchAsync(filter, null, 5000, CancellationToken.None); // invalid
        await service.CountAsync(filter, CancellationToken.None); // the number on the filter button

        Assert.Equal([("no_result", 1), ("total", 1)], recorder.Drain().OrderBy(d => d.Kind, StringComparer.Ordinal).Select(d => (d.Kind, d.Searches)));
    }

    [Fact]
    public async Task Numbers_below_the_limit_are_hidden_and_only_complete_kept_days_are_read()
    {
        var service = new SearchStatisticsService(_store, Recorder(), _options);
        var (from, to) = (new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 17));
        _store.Counts = new SearchCounts([new(from, 9), new(to, 10)], 19, 9, [new("station", "3", "Shown", null, 10), new("station", "4", "Hidden", null, 9)], from);

        var shown = await service.ReadAsync("SG", from, to, CancellationToken.None);
        Assert.Equal((10, 19L, null), (shown!.HideBelow, shown.Total, shown.NoResult));
        Assert.Equal([null, null, 10L], shown.Days.Select(d => d.Searches));
        Assert.Equal("Shown", Assert.Single(shown.Places).NameEn);
        Assert.Equal(from, shown.CountedFrom);

        Assert.Null(await service.ReadAsync("SG", from, new DateOnly(2026, 12, 18), CancellationToken.None)); // today
        Assert.Null(await service.ReadAsync("SG", to, from, CancellationToken.None));
        Assert.NotNull(await service.ReadAsync("SG", new DateOnly(2025, 12, 1), to, CancellationToken.None)); // 13 months
        Assert.Null(await service.ReadAsync("SG", new DateOnly(2025, 11, 30), to, CancellationToken.None));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Store : ISearchStatisticsStore
    {
        public SearchCounts Counts { get; set; } = new([], 0, 0, [], null);

        public Task AddAsync(IReadOnlyCollection<SearchCountDelta> deltas, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<int> DeleteBeforeAsync(DateOnly day, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<SearchCounts> ReadAsync(string country, DateOnly from, DateOnly through, int minimum, int maxPlaces, CancellationToken cancellationToken) => Task.FromResult(Counts);
    }

    private sealed class FakeModel : ISearchReadModel
    {
        public Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(new ReadModelPage([], ["0.5"], Guid.CreateVersion7(), true));

        public Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken) => Task.FromResult(0L);

        public Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
