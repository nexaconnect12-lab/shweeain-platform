using System.Diagnostics.Metrics;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure;

namespace ShweEain.Search.Tests;

public sealed class ReconciliationPlannerTests
{
    private static readonly Guid A = new("00000000-0000-7000-8000-00000000000a");
    private static readonly Guid B = new("00000000-0000-7000-8000-00000000000b");
    private static readonly Guid C = new("00000000-0000-7000-8000-00000000000c");
    private static readonly Guid D = new("00000000-0000-7000-8000-00000000000d");
    private static readonly Guid E = new("00000000-0000-7000-8000-00000000000e");
    private static readonly Guid F = new("00000000-0000-7000-8000-00000000000f");

    [Fact]
    public void Matching_entries_need_nothing()
    {
        var plan = ReconciliationPlanner.Compare(
            [new(A, 2, true), new(B, 3, false)],
            [new(A, 2, false, RowVersion: 2), new(B, 3, true)]);

        Assert.Empty(plan.Republish);
        Assert.Empty(plan.Rewind);
        Assert.Empty(plan.Orphans);
        Assert.Equal(2, plan.SourceCount);
        Assert.Equal(2, plan.IndexCount);
    }

    [Fact]
    public void Missing_and_older_entries_are_republished_including_hidden_ones_never_indexed()
    {
        var plan = ReconciliationPlanner.Compare(
            [new(A, 2, true), new(B, 5, true), new(D, 6, false), new(E, 7, false)],
            [new(B, 4, false, RowVersion: 4), new(D, 5, false, RowVersion: 5)]);

        // A missing, B older, D older. E is hidden and was never indexed: republishing it records a tombstone, so an
        // older snapshot still queued somewhere can never show it.
        Assert.Equal([A, B, D, E], plan.Republish);
        Assert.Empty(plan.Rewind);
    }

    [Fact]
    public void A_different_state_at_the_same_version_is_rewound_so_the_republished_event_applies()
    {
        var plan = ReconciliationPlanner.Compare(
            [new(A, 4, true), new(B, 4, false), new(C, 3, true), new(D, 3, true)],
            [new(A, 4, true), new(B, 4, false, RowVersion: 4), new(C, 3, false), new(D, 3, false, RowVersion: 2)]);

        // A hidden but should be visible; B visible but should be hidden; C state says visible but the row is missing;
        // D row is older than its recorded version.
        Assert.Equal([A, B, C, D], plan.Rewind.Select(r => r.ListingId));
        Assert.Equal([4L, 4, 3, 3], plan.Rewind.Select(r => r.SourceVersion));
        Assert.Empty(plan.Republish);
        Assert.Empty(plan.Ahead);
    }

    [Fact]
    public void Index_ahead_of_the_source_is_rewound_and_reported_and_visible_orphans_are_listed()
    {
        var plan = ReconciliationPlanner.Compare(
            [new(A, 2, true)],
            [new(A, 9, false, RowVersion: 9), new(E, 3, false, RowVersion: 3), new(F, 4, true)]);

        Assert.Equal([A], plan.Ahead);
        Assert.Equal([new RewindItem(A, 2)], plan.Rewind);
        Assert.Empty(plan.Republish);
        Assert.Equal([E], plan.Orphans.Select(o => o.ListingId));
    }

    [Theory]
    [InlineData(null, ReconciliationAction.None)]
    [InlineData(false, ReconciliationAction.HideOrphan)]
    [InlineData(true, ReconciliationAction.None)]
    public void Without_a_source_only_visible_rows_are_orphans(bool? deleted, ReconciliationAction expected)
    {
        var index = deleted is null ? null : new IndexStateEntry(A, 3, deleted.Value, deleted.Value ? null : 3);
        Assert.Equal(expected, ReconciliationPlanner.Classify(null, index));
    }
}

public sealed class SearchCacheTests
{
    private static readonly SearchFilter Filter = new() { Country = "SG", Sort = "newest", MaxDeposit = 1000m };
    private static readonly ResolvedLocation Today = new(new DateOnly(2026, 12, 17));

    private static (CachingSearchReadModel Cached, CountingReadModel Inner, SearchCache Cache) Create(int countSeconds)
    {
        var options = new SearchOptions { DefaultCountryCode = "SG", CountCacheSeconds = countSeconds };
        var cache = new SearchCache(options, new TestMeterFactory());
        var inner = new CountingReadModel();
        return (new CachingSearchReadModel(inner, cache, options), inner, cache);
    }

    [Fact]
    public async Task Counts_are_reused_for_the_same_filter_whatever_the_sort()
    {
        var (cached, inner, cache) = Create(30);
        using (cache)
        {
            Assert.Equal(1, await cached.CountAsync(Filter, DateTimeOffset.UtcNow, Today, default));
            Assert.Equal(1, await cached.CountAsync(Filter with { Sort = "price_asc" }, DateTimeOffset.UtcNow, Today, default));
            Assert.Equal(2, await cached.CountAsync(Filter with { MaxDeposit = 900m }, DateTimeOffset.UtcNow, Today, default));
            Assert.Equal(3, await cached.CountAsync(Filter, DateTimeOffset.UtcNow, new ResolvedLocation(new DateOnly(2026, 12, 18)), default));
            Assert.Equal(3, inner.Counts);
        }
    }

    [Fact]
    public async Task A_zero_lifetime_disables_the_count_cache()
    {
        var (cached, inner, cache) = Create(0);
        using (cache)
        {
            await cached.CountAsync(Filter, DateTimeOffset.UtcNow, Today, default);
            await cached.CountAsync(Filter, DateTimeOffset.UtcNow, Today, default);
            Assert.Equal(2, inner.Counts);
        }
    }

    [Fact]
    public async Task Station_suggestions_are_cached_per_lower_cased_query_date_and_limit()
    {
        var options = new SearchOptions { DefaultCountryCode = "SG" };
        using var cache = new SearchCache(options, new TestMeterFactory());
        var inner = new CountingDirectory();
        var directory = new CachingTransitDirectory(inner, cache, options);
        var day = new DateOnly(2026, 12, 17);

        await directory.SuggestStationsAsync("SG", "Bishan", day, 10, default);
        await directory.SuggestStationsAsync("SG", "bishan", day, 10, default);
        await directory.SuggestStationsAsync("SG", "bishan", day, 5, default);
        await directory.SuggestStationsAsync("SG", "bishan", day.AddDays(1), 10, default);
        await directory.ListLinesAsync("SG", default);
        await directory.ListLinesAsync("SG", default);

        Assert.Equal(3, inner.Suggestions);
        Assert.Equal(1, inner.Lines);
    }

    [Fact]
    public async Task Empty_station_lookups_are_not_cached_so_a_new_station_is_found_at_once()
    {
        var options = new SearchOptions { DefaultCountryCode = "SG" };
        using var cache = new SearchCache(options, new TestMeterFactory());
        var inner = new CountingDirectory();
        var directory = new CachingTransitDirectory(inner, cache, options);
        var day = new DateOnly(2026, 12, 17);

        await directory.SuggestStationsAsync("SG", "zz-none", day, 10, default);
        await directory.SuggestStationsAsync("SG", "zz-none", day, 10, default);

        Assert.Equal(2, inner.Suggestions);
    }

    [Fact]
    public async Task Counts_that_depend_on_the_user_are_never_cached()
    {
        var (cached, inner, cache) = Create(30);
        using (cache)
        {
            await cached.CountAsync(Filter with { ExcludeViewed = true }, DateTimeOffset.UtcNow, Today, default);
            await cached.CountAsync(Filter with { ExcludeViewed = true }, DateTimeOffset.UtcNow, Today, default);
            Assert.Equal(2, inner.Counts);
        }
    }

    [Fact]
    public async Task Counts_of_signed_in_callers_are_never_cached_because_of_their_blocks()
    {
        var (cached, inner, cache) = Create(30);
        using (cache)
        {
            await cached.CountAsync(Filter with { ViewerId = Guid.CreateVersion7() }, DateTimeOffset.UtcNow, Today, default);
            await cached.CountAsync(Filter with { ViewerId = Guid.CreateVersion7() }, DateTimeOffset.UtcNow, Today, default);
            await cached.CountAsync(Filter, DateTimeOffset.UtcNow, Today, default);
            await cached.CountAsync(Filter, DateTimeOffset.UtcNow, Today, default);
            Assert.Equal(3, inner.Counts);
        }
    }

    [Fact]
    public async Task Location_resolutions_are_cached_only_when_valid()
    {
        var (cached, inner, cache) = Create(30);
        using (cache)
        {
            var day = new DateOnly(2026, 12, 17);
            await cached.ResolveLocationAsync("SG", new LocationFilter { Stations = [1, 2] }, day, default);
            await cached.ResolveLocationAsync("SG", new LocationFilter { Stations = [1, 2] }, day, default);
            await cached.ResolveLocationAsync("SG", new LocationFilter { Stations = [99] }, day, default);
            await cached.ResolveLocationAsync("SG", new LocationFilter { Stations = [99] }, day, default);
            Assert.Equal(3, inner.Resolutions);
        }
    }

    private sealed class CountingReadModel : ISearchReadModel
    {
        public int Counts { get; private set; }

        public Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken) => Task.FromResult((long)++Counts);

        public int Resolutions { get; private set; }

        public Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken)
        {
            Resolutions++;
            var errors = location.Stations?.Contains(99) == true
                ? new Dictionary<string, string[]> { ["location.stations"] = ["Unknown station."] }
                : new Dictionary<string, string[]>();
            return Task.FromResult(new LocationResolution(errors, null, null));
        }
    }

    private sealed class CountingDirectory : ITransitDirectory
    {
        public int Suggestions { get; private set; }

        public int Lines { get; private set; }

        public Task<IReadOnlyList<StationSuggestion>> SuggestStationsAsync(string countryCode, string query, DateOnly today, int limit, CancellationToken cancellationToken)
        {
            Suggestions++;
            return Task.FromResult<IReadOnlyList<StationSuggestion>>(query.StartsWith("zz", StringComparison.Ordinal) ? [] : [new StationSuggestion(1, "Bishan", null, [])]);
        }

        public Task<IReadOnlyList<TransitLineSummary>> ListLinesAsync(string countryCode, CancellationToken cancellationToken)
        {
            Lines++;
            return Task.FromResult<IReadOnlyList<TransitLineSummary>>([new TransitLineSummary("NSL", "mrt", "#D42E12", "North South Line", null, 1)]);
        }

        public Task<IReadOnlyList<AreaSummary>> ListAreasAsync(string countryCode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AreaSummary>>([]);

        public Task<IReadOnlyList<StationSuggestion>> ListStationsAsync(string countryCode, DateOnly today, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StationSuggestion>>([new StationSuggestion(1, "Bishan", null, [])]);
    }
}

internal sealed class TestMeterFactory : IMeterFactory
{
    private readonly List<Meter> _meters = [];

    public Meter Create(MeterOptions options)
    {
        var meter = new Meter(options.Name, options.Version, options.Tags, this);
        _meters.Add(meter);
        return meter;
    }

    public void Dispose() => _meters.ForEach(m => m.Dispose());
}

public sealed class IndexerMetricsTests
{
    [Fact]
    public void Lag_comes_from_the_relay_header_in_milliseconds_and_falls_back_to_the_amqp_timestamp()
    {
        using var factory = new TestMeterFactory();
        var metrics = new IndexerMetrics(factory);
        var recorded = new List<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Scope == factory && instrument.Name == "shweeain.event.lag")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => recorded.Add(value));
        listener.Start();

        var now = new DateTimeOffset(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Headers = new Dictionary<string, object?> { ["x-shweeain-occurred-at"] = now.AddMilliseconds(-1500).ToUnixTimeMilliseconds() } }, now);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Timestamp = new RabbitMQ.Client.AmqpTimestamp(now.AddSeconds(-4).ToUnixTimeSeconds()) }, now);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Headers = new Dictionary<string, object?> { ["x-shweeain-occurred-at"] = now.AddSeconds(30).ToUnixTimeMilliseconds() } }, now);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties(), now);

        // Clock skew (an event "from the future") counts as zero lag; a message with neither value records nothing.
        Assert.Equal([1.5, 4, 0], recorded);
    }

    [Fact]
    public void Republished_and_redriven_messages_are_tagged_as_replays()
    {
        using var factory = new TestMeterFactory();
        var metrics = new IndexerMetrics(factory);
        var replays = new List<bool>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Scope == factory && instrument.Name == "shweeain.event.lag")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "replay")
                {
                    replays.Add((bool)tag.Value!);
                }
            }
        });
        listener.Start();

        var now = new DateTimeOffset(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
        var at = now.AddSeconds(-1).ToUnixTimeMilliseconds();
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Type = "listing.published", Headers = new Dictionary<string, object?> { ["x-shweeain-occurred-at"] = at } }, now);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Type = "listing.snapshot_republished", Headers = new Dictionary<string, object?> { ["x-shweeain-occurred-at"] = at } }, now);
        metrics.Applied("search.indexer", new RabbitMQ.Client.BasicProperties { Type = "listing.published", Headers = new Dictionary<string, object?> { ["x-shweeain-occurred-at"] = at, [SearchIndexerCommands.RedrivenHeader] = 1 } }, now);

        Assert.Equal([false, true, true], replays);
    }
}
