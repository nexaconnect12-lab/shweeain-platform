namespace ShweEain.Listing.Application;

/// <summary>Counts to add to one listing's row for one day.</summary>
public sealed record DailyStatDelta(Guid ListingId, DateOnly Day, int Views, int Shares);

/// <summary>One day's counts of a listing.</summary>
public sealed record DailyStat(DateOnly Day, int Views, int Shares);

/// <summary>
/// Collects listing-page views and share taps in memory (FR-LST-08 statistics, Phase 14); a background job writes them
/// to the database every <see cref="ListingOptions.StatsFlushSeconds"/> seconds, so a page view costs no write. Nothing
/// about the viewer is kept: only the listing, the day and the counts. Counts held in memory are lost if the process
/// stops without its final write, and beyond <see cref="ListingOptions.MaxPendingStats"/> listing-days new ones are
/// dropped until the next write, so the figures are a close count, not an exact one.
/// </summary>
public sealed class ListingStatsRecorder
{
    private readonly Dictionary<(Guid ListingId, DateOnly Day), (int Views, int Shares)> _pending = [];
    private readonly Dictionary<string, int> _clientViews = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private readonly ListingOptions _options;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;
    private long _dropped;
    private long _clientMinute = -1;
    private long _throttled;

    public ListingStatsRecorder(ListingOptions options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _clock = clock;
        _zone = TimeZoneInfo.FindSystemTimeZoneById(options.StatsTimeZone);
    }

    /// <summary>Listing-days not counted since the start because the buffer was full.</summary>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Today in <see cref="ListingOptions.StatsTimeZone"/>.</summary>
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _zone).DateTime);

    /// <summary>Views not counted since the start because their client passed <see cref="ListingOptions.ViewsPerClientPerMinute"/>.</summary>
    public long Throttled => Interlocked.Read(ref _throttled);

    /// <summary>
    /// Counts a view. <paramref name="clientKey"/> (an IP address or IPv6 /64 prefix) only limits how many views one
    /// client adds per minute (security review M3); it is held in memory for the current minute and never stored.
    /// </summary>
    public void RecordView(Guid listingId, string? clientKey = null)
    {
        if (clientKey is not null && !AllowClient(clientKey))
        {
            Interlocked.Increment(ref _throttled);
            return;
        }

        Add(listingId, 1, 0);
    }

    public void RecordShare(Guid listingId) => Add(listingId, 0, 1);

    /// <summary>Takes everything collected so far.</summary>
    public IReadOnlyList<DailyStatDelta> Drain()
    {
        lock (_gate)
        {
            var drained = _pending.Select(p => new DailyStatDelta(p.Key.ListingId, p.Key.Day, p.Value.Views, p.Value.Shares)).ToList();
            _pending.Clear();
            return drained;
        }
    }

    /// <summary>Puts back counts whose write failed, as far as there is room.</summary>
    public void Restore(IReadOnlyCollection<DailyStatDelta> deltas)
    {
        ArgumentNullException.ThrowIfNull(deltas);
        foreach (var d in deltas)
        {
            Add(d.ListingId, d.Views, d.Shares, d.Day);
        }
    }

    private bool AllowClient(string clientKey)
    {
        var minute = _clock.GetUtcNow().ToUnixTimeSeconds() / 60;
        lock (_gate)
        {
            if (minute != _clientMinute)
            {
                _clientViews.Clear();
                _clientMinute = minute;
            }

            if (_clientViews.TryGetValue(clientKey, out var count))
            {
                if (count >= _options.ViewsPerClientPerMinute)
                {
                    return false;
                }

                _clientViews[clientKey] = count + 1;
                return true;
            }

            // Bounded like the counts: beyond the limit, new clients are not counted until the next minute.
            if (_clientViews.Count >= _options.MaxPendingStats)
            {
                return false;
            }

            _clientViews[clientKey] = 1;
            return true;
        }
    }

    private static int Saturate(long value) => (int)Math.Min(value, int.MaxValue);

    private void Add(Guid listingId, int views, int shares, DateOnly? day = null)
    {
        var key = (listingId, day ?? Today);
        lock (_gate)
        {
            if (_pending.TryGetValue(key, out var current))
            {
                _pending[key] = (Saturate((long)current.Views + views), Saturate((long)current.Shares + shares));
                return;
            }

            if (_pending.Count >= _options.MaxPendingStats)
            {
                Interlocked.Increment(ref _dropped);
                return;
            }

            _pending[key] = (views, shares);
        }
    }
}
