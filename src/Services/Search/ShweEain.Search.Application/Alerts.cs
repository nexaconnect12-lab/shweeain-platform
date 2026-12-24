using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;

namespace ShweEain.Search.Application;

// Saved rooms, saved searches and alert matching (Phase 16, ADR-0016). Search hosts the Saved Search & Alerts context
// because matching must use the search predicate builder (DOMAIN_EVENTS.md §6); its tables are in schema "alert".

/// <summary>Limits and timings of saved rooms, saved searches and the alert matcher (section <c>Alerts</c>).</summary>
public sealed class AlertOptions
{
    public const string SectionName = "Alerts";

    /// <summary>Runs the matcher in Search.Indexer. Saved rooms and searches work without it.</summary>
    public bool MatcherEnabled { get; set; } = true;

    [Range(1, 5000)] public int MaxSavedListings { get; set; } = 500;

    [Range(1, 100)] public int MaxSavedSearches { get; set; } = 10;

    [Range(10, 200)] public int MaxNameLength { get; set; } = 60;

    /// <summary>A saved listing that is no longer live is dropped after this many days (it shows as unavailable until then).</summary>
    [Range(1, 3650)] public int UnavailableRetentionDays { get; set; } = 90;

    [Range(1, 200)] public int SavedListingsPageSize { get; set; } = 50;

    /// <summary>How often the matcher looks for new listings and requests. Bounds the alert delay (agreement: 60 s).</summary>
    [Range(100, 60_000)] public int PollIntervalMilliseconds { get; set; } = 2000;

    [Range(1, 1000)] public int CandidateBatchSize { get; set; } = 100;

    /// <summary>Saved-search filters per SQL statement when matching.</summary>
    [Range(1, 200)] public int MatchChunkSize { get; set; } = 50;

    /// <summary>Advertisers alerted for one new Room Wanted request (each with their newest fitting listing).</summary>
    [Range(1, 10_000)] public int WantedMaxListings { get; set; } = 500;

    /// <summary>Requests listed for one listing (newest first).</summary>
    [Range(1, 500)] public int WantedMatchLimit { get; set; } = 50;

    /// <summary>Most active requests one wanted-matches call checks (cost bound, newest first).</summary>
    [Range(50, 100_000)] public int WantedMatchMaxScan { get; set; } = 2000;

    /// <summary>Wanted-matches calls per user a minute (an expensive read).</summary>
    [Range(1, 1000)] public int WantedMatchesPerMinute { get; set; } = 10;

    /// <summary>Requests per minute per signed-in user for the saved endpoints (reads and writes separately).</summary>
    [Range(1, 10_000)] public int ReadsPerMinute { get; set; } = 120;

    [Range(1, 10_000)] public int WritesPerMinute { get; set; } = 30;
}

public static class AlertValues
{
    public const string Instant = "instant";
    public const string Daily = "daily";

    public static readonly IReadOnlySet<string> Frequencies = new HashSet<string>(StringComparer.Ordinal) { Instant, Daily };

    /// <summary>Event type of an alert (exchange <c>alert.events</c>), consumed by Notification.</summary>
    public const string MatchedEvent = "alert.matched";

    public const string SavedSearchKind = "saved_search";
    public const string WantedRequestKind = "wanted_request";
}

public sealed record SavedSearchView(
    Guid Id,
    string Name,
    SearchFilter Filter,
    string Frequency,
    bool AlertsEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A saved listing; <c>Item</c> is null when the listing is no longer live.</summary>
public sealed record SavedListingView(Guid ListingId, DateTimeOffset SavedAt, SearchItem? Item);

public sealed record SavedListingPage(IReadOnlyList<SavedListingView> Items, string? NextCursor);

/// <summary>What a saved search needs to be matched without another lookup.</summary>
public sealed record StoredSavedSearch(
    Guid Id,
    Guid UserId,
    string Name,
    string FilterJson,
    string CountryCode,
    string? PriceBasis,
    decimal? PriceMax,
    double? PostalLatitude,
    double? PostalLongitude,
    string Frequency,
    bool AlertsEnabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public enum SaveOutcome
{
    Saved,
    NotFound,
    LimitReached,
    AccountClosed,
    Invalid,
}

public sealed record SaveResult<T>(SaveOutcome Outcome, T? Value = default, IReadOnlyDictionary<string, string[]>? Errors = null);

/// <summary>Persistence of saved rooms and saved searches (Search.Infrastructure, schema <c>alert</c>).</summary>
public interface IAlertStore
{
    /// <summary>True when the account was deleted (Profile replica): nothing may be stored for it again.</summary>
    Task<bool> IsAccountClosedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Saves a live listing; idempotent. False when the listing is not live, null when the limit is reached.</summary>
    Task<bool?> SaveListingAsync(Guid userId, Guid listingId, int limit, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> RemoveListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken);

    Task<SavedListingPage> SavedListingsAsync(Guid userId, string? cursor, int pageSize, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> SavedListingIdsAsync(Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredSavedSearch>> SavedSearchesAsync(Guid userId, CancellationToken cancellationToken);

    Task<StoredSavedSearch?> FindSavedSearchAsync(Guid userId, Guid id, CancellationToken cancellationToken);

    /// <summary>Adds the search unless the user already has <paramref name="limit"/>; false when the limit is reached.</summary>
    Task<bool> AddSavedSearchAsync(StoredSavedSearch search, int limit, CancellationToken cancellationToken);

    Task<bool> UpdateSavedSearchAsync(StoredSavedSearch search, CancellationToken cancellationToken);

    Task<bool> RemoveSavedSearchAsync(Guid userId, Guid id, CancellationToken cancellationToken);
}

/// <summary>The input of a saved search; null fields of an update keep their value.</summary>
public sealed record SavedSearchInput(string? Name, SearchFilter? Filter, string? Frequency, bool? AlertsEnabled);

/// <summary>Saved rooms (FR-TEN-01) and saved searches (FR-SRCH-17) of signed-in users.</summary>
public sealed class SavedService(IAlertStore store, ISearchReadModel readModel, SearchOptions searchOptions, AlertOptions options, TimeProvider clock)
{
    public async Task<SaveOutcome> SaveListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken)
    {
        if (await store.IsAccountClosedAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return SaveOutcome.AccountClosed;
        }

        return await store.SaveListingAsync(userId, listingId, options.MaxSavedListings, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false) switch
        {
            true => SaveOutcome.Saved,
            false => SaveOutcome.NotFound,
            null => SaveOutcome.LimitReached,
        };
    }

    public Task<bool> RemoveListingAsync(Guid userId, Guid listingId, CancellationToken cancellationToken) =>
        store.RemoveListingAsync(userId, listingId, cancellationToken);

    public Task<SavedListingPage> SavedListingsAsync(Guid userId, string? cursor, CancellationToken cancellationToken) =>
        store.SavedListingsAsync(userId, cursor, options.SavedListingsPageSize, clock.GetUtcNow(), cancellationToken);

    public Task<IReadOnlyList<Guid>> SavedListingIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        store.SavedListingIdsAsync(userId, cancellationToken);

    public async Task<IReadOnlyList<SavedSearchView>> SavedSearchesAsync(Guid userId, CancellationToken cancellationToken) =>
        [.. (await store.SavedSearchesAsync(userId, cancellationToken).ConfigureAwait(false)).Select(View)];

    public async Task<SaveResult<SavedSearchView>> AddSavedSearchAsync(Guid userId, SavedSearchInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (input.Name is null)
        {
            errors["name"] = ["Required."];
        }

        if (input.Filter is null)
        {
            errors["filter"] = ["Required."];
        }

        if (input.Frequency is null)
        {
            errors["frequency"] = ["Required."];
        }

        if (errors.Count > 0)
        {
            return new SaveResult<SavedSearchView>(SaveOutcome.Invalid, Errors: errors);
        }

        if (await store.IsAccountClosedAsync(userId, cancellationToken).ConfigureAwait(false))
        {
            return new SaveResult<SavedSearchView>(SaveOutcome.AccountClosed);
        }

        var now = clock.GetUtcNow();
        var (search, problems) = await BuildAsync(new StoredSavedSearch(Guid.CreateVersion7(now), userId, string.Empty, string.Empty, string.Empty, null, null, null, null, AlertValues.Instant, true, now, now), input, cancellationToken).ConfigureAwait(false);
        if (search is null)
        {
            return new SaveResult<SavedSearchView>(SaveOutcome.Invalid, Errors: problems);
        }

        return await store.AddSavedSearchAsync(search, options.MaxSavedSearches, cancellationToken).ConfigureAwait(false)
            ? new SaveResult<SavedSearchView>(SaveOutcome.Saved, View(search))
            : new SaveResult<SavedSearchView>(SaveOutcome.LimitReached);
    }

    public async Task<SaveResult<SavedSearchView>> UpdateSavedSearchAsync(Guid userId, Guid id, SavedSearchInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var current = await store.FindSavedSearchAsync(userId, id, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            return new SaveResult<SavedSearchView>(SaveOutcome.NotFound);
        }

        var (search, problems) = await BuildAsync(current with { UpdatedAt = clock.GetUtcNow() }, input, cancellationToken).ConfigureAwait(false);
        if (search is null)
        {
            return new SaveResult<SavedSearchView>(SaveOutcome.Invalid, Errors: problems);
        }

        return await store.UpdateSavedSearchAsync(search, cancellationToken).ConfigureAwait(false)
            ? new SaveResult<SavedSearchView>(SaveOutcome.Saved, View(search))
            : new SaveResult<SavedSearchView>(SaveOutcome.NotFound);
    }

    public Task<bool> RemoveSavedSearchAsync(Guid userId, Guid id, CancellationToken cancellationToken) =>
        store.RemoveSavedSearchAsync(userId, id, cancellationToken);

    /// <summary>Applies the input to <paramref name="current"/>: the filter through the search validator and location checks.</summary>
    private async Task<(StoredSavedSearch? Search, IReadOnlyDictionary<string, string[]>? Errors)> BuildAsync(StoredSavedSearch current, SavedSearchInput input, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var search = current;
        if (input.Name is not null)
        {
            var name = input.Name.Trim();
            if (name.Length == 0 || name.Length > options.MaxNameLength)
            {
                errors["name"] = [$"Must be 1–{options.MaxNameLength} characters."];
            }
            else if (name.Any(Forbidden))
            {
                errors["name"] = ["Control or invisible characters are not allowed."];
            }

            search = search with { Name = name };
        }

        if (input.Frequency is not null)
        {
            if (!AlertValues.Frequencies.Contains(input.Frequency))
            {
                errors["frequency"] = ["Must be instant or daily."];
            }

            search = search with { Frequency = input.Frequency };
        }

        if (input.AlertsEnabled is { } enabled)
        {
            search = search with { AlertsEnabled = enabled };
        }

        if (input.Filter is { } filter)
        {
            foreach (var (key, messages) in SearchFilterValidator.Validate(filter, searchOptions))
            {
                errors["filter." + key] = messages;
            }

            if (errors.Count == 0)
            {
                // The sort describes how results are shown, not which rooms fit: an alert ignores it.
                var normalized = SearchFilterValidator.Normalize(filter, searchOptions) with { Sort = null };
                var resolution = await ResolveAsync(normalized, cancellationToken).ConfigureAwait(false);
                foreach (var (key, messages) in resolution.Errors)
                {
                    errors["filter." + key] = messages;
                }

                search = search with
                {
                    FilterJson = JsonSerializer.Serialize(normalized, SearchJson.Options),
                    CountryCode = normalized.Country!,
                    PriceBasis = normalized.Price?.Basis,
                    PriceMax = normalized.Price?.Max,
                    PostalLatitude = resolution.PostalLatitude,
                    PostalLongitude = resolution.PostalLongitude,
                };
            }
        }

        return errors.Count > 0 ? (null, errors) : (search, null);
    }

    private async Task<LocationResolution> ResolveAsync(SearchFilter normalized, CancellationToken cancellationToken)
    {
        if (normalized.Location is not { } location || (location.Stations is null && location.Lines is null && location.Areas is null && location.PostalCode is null))
        {
            return new LocationResolution(new Dictionary<string, string[]>(), null, null);
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(searchOptions.Location.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        return await readModel.ResolveLocationAsync(normalized.Country!, location, today, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Control and format characters (invisible), except the joiners Myanmar text needs.</summary>
    internal static bool Forbidden(char c) =>
        char.IsControl(c) || (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format && c is not ('\u200C' or '\u200D'));

    internal static SavedSearchView View(StoredSavedSearch s) =>
        new(s.Id, s.Name, JsonSerializer.Deserialize<SearchFilter>(s.FilterJson, SearchJson.Options)!, s.Frequency, s.AlertsEnabled, s.CreatedAt, s.UpdatedAt);
}
