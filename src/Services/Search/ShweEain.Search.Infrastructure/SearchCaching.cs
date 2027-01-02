using System.Diagnostics.Metrics;
using Microsoft.Extensions.Caching.Memory;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// One bounded in-process cache for search (SEARCH_PERFORMANCE_PLAN §4): result counts for <c>Search:CountCacheSeconds</c>
/// and station suggestions and the line list for <c>Search:Location:StationSuggestionCacheSeconds</c>. Each entry has
/// size 1; <c>Search:CacheMaxEntries</c> bounds the total. Hits and misses are counted (<c>shweeain.search.cache</c>).
/// </summary>
internal sealed class SearchCache : IDisposable
{
    private readonly MemoryCache _cache;
    private readonly Counter<long> _lookups;

    public SearchCache(SearchOptions options, IMeterFactory meters)
    {
        ArgumentNullException.ThrowIfNull(options);
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = options.CacheMaxEntries });
        _lookups = meters.Create("ShweEain.Search").CreateCounter<long>("shweeain.search.cache", "{lookup}", "Search cache lookups by cache and result");
    }

    /// <summary>
    /// Returns the cached value or loads it. Values <paramref name="cacheable"/> rejects (empty or failed lookups) are
    /// returned but not stored, so a station or line added meanwhile is found at once. Concurrent misses each load
    /// (no single-flight): the loads are cheap, bounded queries.
    /// </summary>
    public async Task<T> GetOrAddAsync<T>(string cache, string key, int seconds, Func<Task<T>> load, Func<T, bool>? cacheable = null)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (seconds <= 0)
        {
            return await load().ConfigureAwait(false);
        }

        var fullKey = cache + "\u001f" + key;
        if (_cache.TryGetValue(fullKey, out T? hit) && hit is not null)
        {
            _lookups.Add(1, new KeyValuePair<string, object?>("cache", cache), new KeyValuePair<string, object?>("result", "hit"));
            return hit;
        }

        _lookups.Add(1, new KeyValuePair<string, object?>("cache", cache), new KeyValuePair<string, object?>("result", "miss"));
        var value = await load().ConfigureAwait(false);
        if (cacheable?.Invoke(value) ?? true)
        {
            _cache.Set(fullKey, value, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(seconds) });
        }

        return value;
    }

    public void Dispose() => _cache.Dispose();
}

/// <summary>
/// Caches counts (the filter's hash without the sort, the local date) and successful location resolutions for
/// <c>Search:CountCacheSeconds</c>; searches are never cached. A cached count can be up to that many seconds old
/// (SEARCH_PERFORMANCE_PLAN §4). Filters that depend on the user (<c>excludeViewed</c>, and every signed-in count because of the caller's blocks) are
/// never cached: the key has no user.
/// </summary>
internal sealed class CachingSearchReadModel(ISearchReadModel inner, SearchCache cache, SearchOptions options) : ISearchReadModel
{
    public Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken) => inner.QueryAsync(query, cancellationToken);

    public Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(location);
        if (filter.ExcludeViewed == true || filter.ViewerId is not null)
        {
            return inner.CountAsync(filter, asOf, location, cancellationToken);
        }

        var key = SearchFilterValidator.Hash(filter with { Sort = null }) + "|" + location.Today.DayNumber;
        return cache.GetOrAddAsync("count", key, options.CountCacheSeconds, () => inner.CountAsync(filter, asOf, location, cancellationToken));
    }

    public Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(location);
        var key = string.Join('|', countryCode, SearchFilterValidator.Hash(new SearchFilter { Location = location }), today.DayNumber);
        return cache.GetOrAddAsync("location", key, options.CountCacheSeconds, () => inner.ResolveLocationAsync(countryCode, location, today, cancellationToken), r => r.Errors.Count == 0);
    }
}

/// <summary>Caches station suggestions by (country, lower-cased query, date, limit) and the line list by country (K-43).</summary>
internal sealed class CachingTransitDirectory(ITransitDirectory inner, SearchCache cache, SearchOptions options) : ITransitDirectory
{
    public Task<IReadOnlyList<StationSuggestion>> SuggestStationsAsync(string countryCode, string query, DateOnly today, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var key = string.Join('|', countryCode, query.ToLowerInvariant(), today.DayNumber, limit);
        return cache.GetOrAddAsync("stations", key, options.Location.StationSuggestionCacheSeconds, () => inner.SuggestStationsAsync(countryCode, query, today, limit, cancellationToken), r => r.Count > 0);
    }

    public Task<IReadOnlyList<TransitLineSummary>> ListLinesAsync(string countryCode, CancellationToken cancellationToken) =>
        cache.GetOrAddAsync("lines", countryCode, options.Location.StationSuggestionCacheSeconds, () => inner.ListLinesAsync(countryCode, cancellationToken), r => r.Count > 0);

    public Task<IReadOnlyList<AreaSummary>> ListAreasAsync(string countryCode, CancellationToken cancellationToken) =>
        cache.GetOrAddAsync("areas", countryCode, options.Location.StationSuggestionCacheSeconds, () => inner.ListAreasAsync(countryCode, cancellationToken), r => r.Count > 0);

    public Task<IReadOnlyList<StationSuggestion>> ListStationsAsync(string countryCode, DateOnly today, CancellationToken cancellationToken) =>
        cache.GetOrAddAsync("station-directory", string.Join('|', countryCode, today.DayNumber), options.Location.StationSuggestionCacheSeconds,
            () => inner.ListStationsAsync(countryCode, today, cancellationToken), r => r.Count > 0);
}

/// <summary>Reuses sitemap pages for <c>Search:SitemapCacheSeconds</c> (K-87); nothing is kept for a country without ads.</summary>
internal sealed class CachingSitemapSource(ISitemapSource inner, SearchCache cache, SearchOptions options) : ISitemapSource
{
    public Task<long> CountAsync(string countryCode, DateTimeOffset asOf, CancellationToken cancellationToken) =>
        cache.GetOrAddAsync("sitemap-count", countryCode, options.SitemapCacheSeconds, () => inner.CountAsync(countryCode, asOf, cancellationToken), c => c > 0);

    public Task<IReadOnlyList<SitemapEntry>> ListAsync(string countryCode, DateTimeOffset asOf, int offset, int limit, CancellationToken cancellationToken) =>
        cache.GetOrAddAsync("sitemap", string.Join('|', countryCode, offset, limit), options.SitemapCacheSeconds,
            () => inner.ListAsync(countryCode, asOf, offset, limit, cancellationToken), r => r.Count > 0);
}
