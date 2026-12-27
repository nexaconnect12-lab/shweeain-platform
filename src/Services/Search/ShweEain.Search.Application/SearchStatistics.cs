using System.ComponentModel.DataAnnotations;

namespace ShweEain.Search.Application;

/// <summary>Anonymous daily search counts (configuration section <c>SearchStatistics</c>, ADR-0024).</summary>
public sealed class SearchStatisticsOptions
{
    public const string SectionName = "SearchStatistics";

    /// <summary>The smallest number shown; anything lower is only "fewer than". The owner chose 10, so it can only be raised.</summary>
    [Range(10, 1000)] public int HideBelow { get; set; } = 10;

    /// <summary>Calendar months kept, the current one included. The owner chose 13, so it can only be lowered.</summary>
    [Range(1, 13)] public int RetentionMonths { get; set; } = 13;

    [Range(1, 3600)] public int FlushSeconds { get; set; } = 30;

    /// <summary>Different day-and-place pairs held in memory between two writes.</summary>
    [Range(100, 1_000_000)] public int MaxPending { get; set; } = 20_000;

    /// <summary>Most searched places listed per kind.</summary>
    [Range(1, 500)] public int MaxPlaces { get; set; } = 30;
}

public static class SearchStatKind
{
    /// <summary>Searches with at least one filter.</summary>
    public const string Total = "total";

    /// <summary>Those that found nothing.</summary>
    public const string NoResult = "no_result";
    public const string Station = "station";
    public const string Line = "line";
    public const string Area = "area";

    public static readonly IReadOnlyList<string> All = [Total, NoResult, Station, Line, Area];
}

/// <summary>Searches to add to one day's count. <paramref name="Place"/> is a station or area ID or a line code, empty for the totals.</summary>
public sealed record SearchCountDelta(DateOnly Day, string Country, string Kind, string Place, int Searches);

public sealed record DaySearches(DateOnly Day, long Searches);

public sealed record PlaceSearches(string Kind, string Place, string NameEn, string? NameMy, long Searches);

/// <summary>Raw counts of a period; <see cref="Places"/> holds only places at or above the asked minimum, <paramref name="CountedFrom"/> is the first day with a count, of any period.</summary>
public sealed record SearchCounts(IReadOnlyList<DaySearches> Days, long Total, long NoResult, IReadOnlyList<PlaceSearches> Places, DateOnly? CountedFrom);

public interface ISearchStatisticsStore
{
    Task AddAsync(IReadOnlyCollection<SearchCountDelta> deltas, CancellationToken cancellationToken);

    Task<int> DeleteBeforeAsync(DateOnly day, CancellationToken cancellationToken);

    Task<SearchCounts> ReadAsync(string country, DateOnly from, DateOnly through, int minimum, int maxPlaces, CancellationToken cancellationToken);
}

/// <summary>A day's searches; null when there were fewer than <c>HideBelow</c>.</summary>
public sealed record ShownDay(DateOnly Day, long? Searches);

/// <summary>What the portal may see: every number below <paramref name="HideBelow"/> is null, and such places are left out.</summary>
public sealed record SearchStatistics(int HideBelow, long? Total, long? NoResult, IReadOnlyList<ShownDay> Days, IReadOnlyList<PlaceSearches> Places, DateOnly? CountedFrom);

/// <summary>
/// Counts searches in memory (ADR-0024); a background job adds them to the daily rows. It takes from a search only the
/// chosen stations, lines and areas and whether anything was found. Who searched, typed text, postal codes, map points
/// and other filters never reach it, and places searched together are counted apart. The figures are close, not exact:
/// counts are lost when the process dies, and beyond <see cref="SearchStatisticsOptions.MaxPending"/> pairs.
/// </summary>
public sealed class SearchStatisticsRecorder
{
    private readonly Dictionary<(DateOnly Day, string Country, string Kind, string Place), int> _pending = [];
    private readonly Lock _gate = new();
    private readonly SearchStatisticsOptions _options;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;

    public SearchStatisticsRecorder(SearchStatisticsOptions options, SearchOptions search, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(search);
        _options = options;
        _clock = clock;
        _zone = TimeZoneInfo.FindSystemTimeZoneById(search.Location.TimeZoneId);
    }

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _zone).DateTime);

    /// <summary>The first day still kept: the start of the oldest of <see cref="SearchStatisticsOptions.RetentionMonths"/> calendar months.</summary>
    public DateOnly OldestDay => new DateOnly(Today.Year, Today.Month, 1).AddMonths(1 - _options.RetentionMonths);

    /// <summary>Counts one normalised, valid search. Just opening the list, without any filter, is not a search.</summary>
    public void Record(SearchFilter normalized, bool found)
    {
        ArgumentNullException.ThrowIfNull(normalized);
        if (!HasCriteria(normalized))
        {
            return;
        }

        var day = Today;
        var country = normalized.Country!;
        lock (_gate)
        {
            Add((day, country, SearchStatKind.Total, string.Empty), 1);
            if (!found)
            {
                Add((day, country, SearchStatKind.NoResult, string.Empty), 1);
            }

            foreach (var station in normalized.Location?.Stations ?? [])
            {
                Add((day, country, SearchStatKind.Station, station.ToString(System.Globalization.CultureInfo.InvariantCulture)), 1);
            }

            foreach (var line in normalized.Location?.Lines ?? [])
            {
                Add((day, country, SearchStatKind.Line, line), 1);
            }

            foreach (var area in normalized.Location?.Areas ?? [])
            {
                Add((day, country, SearchStatKind.Area, area.ToString(System.Globalization.CultureInfo.InvariantCulture)), 1);
            }
        }
    }

    /// <summary>Takes everything counted so far.</summary>
    public IReadOnlyList<SearchCountDelta> Drain()
    {
        lock (_gate)
        {
            var drained = _pending.Select(p => new SearchCountDelta(p.Key.Day, p.Key.Country, p.Key.Kind, p.Key.Place, p.Value)).ToList();
            _pending.Clear();
            return drained;
        }
    }

    /// <summary>Puts back counts whose write failed, as far as there is room.</summary>
    public void Restore(IReadOnlyCollection<SearchCountDelta> deltas)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        lock (_gate)
        {
            foreach (var d in deltas)
            {
                Add((d.Day, d.Country, d.Kind, d.Place), d.Searches);
            }
        }
    }

    internal static bool HasCriteria(SearchFilter normalized) =>
        (normalized with
        {
            Sort = null,
            ViewerId = null,
            Location = normalized.Location == new LocationFilter() ? null : normalized.Location,
            Price = normalized.Price is { Min: null, Max: null } ? null : normalized.Price,
        }) != new SearchFilter { FilterVersion = normalized.FilterVersion, Country = normalized.Country };

    private void Add((DateOnly, string, string, string) key, int searches)
    {
        if (_pending.TryGetValue(key, out var current))
        {
            _pending[key] = (int)Math.Min((long)current + searches, int.MaxValue);
        }
        else if (_pending.Count < _options.MaxPending)
        {
            _pending[key] = searches;
        }
    }
}

/// <summary>Reads the daily counts for the portal and hides the small ones (ADR-0024).</summary>
public sealed class SearchStatisticsService(ISearchStatisticsStore store, SearchStatisticsRecorder recorder, SearchStatisticsOptions options)
{
    /// <summary>Null when the period is not made of complete, kept days: a day still running would let small steps be seen.</summary>
    public async Task<SearchStatistics?> ReadAsync(string country, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (from > to || to >= recorder.Today || from < recorder.OldestDay)
        {
            return null;
        }

        var counts = await store.ReadAsync(country, from, to, options.HideBelow, options.MaxPlaces, cancellationToken).ConfigureAwait(false);
        var days = counts.Days.ToDictionary(d => d.Day, d => d.Searches);
        return new SearchStatistics(
            options.HideBelow,
            Shown(counts.Total),
            Shown(counts.NoResult),
            [.. Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(from.AddDays).Select(d => new ShownDay(d, Shown(days.GetValueOrDefault(d))))],
            [.. counts.Places.Where(p => p.Searches >= options.HideBelow)],
            counts.CountedFrom);
    }

    private long? Shown(long searches) => searches >= options.HideBelow ? searches : null;
}
