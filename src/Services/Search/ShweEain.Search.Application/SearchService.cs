namespace ShweEain.Search.Application;

/// <summary>
/// One search result (no contact data, no advertiser ID). Enum values are snake_case; null means unknown.
/// <c>DistanceFromPointM</c>: straight line to the searched point in steps of <c>Search:Location:PointDistanceStepMeters</c>,
/// null without a point and when the ad names only the town (K-229).
/// </summary>
public sealed record SearchItem(
    Guid ListingId,
    string? TitleMy,
    string? TitleEn,
    string PropertyType,
    string FlatType,
    string Arrangement,
    IReadOnlyList<string> RoomTypes,
    IReadOnlyList<string> BathroomTypes,
    IReadOnlyList<string> Furnishings,
    IReadOnlyList<string> BedTypes,
    decimal PriceAmount,
    string Currency,
    string PriceBasis,
    string PricePeriod,
    string DepositStatus,
    decimal? DepositAmount,
    bool DepositAmountDerived,
    string AgentFeeStatus,
    decimal? AgentFeeAmount,
    string UtilitiesStatus,
    decimal? EstMonthlyTotal,
    decimal? EstMoveInTotal,
    bool CostEstimateComplete,
    int? MaxOccupancy,
    int? CurrentOccupants,
    int? AvailableSpaces,
    string OwnerStaying,
    string CookingPolicy,
    string SmokingPolicy,
    string VisitorPolicy,
    string PetPolicy,
    DateOnly AvailableFrom,
    int? MinLeaseMonths,
    int? MaxLeaseMonths,
    IReadOnlyList<int> AmenityIds,
    string AdvertiserType,
    bool ContactVerified,
    int PhotoCount,
    DateTimeOffset ListedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? AvailabilityConfirmedAt,
    decimal? Score,
    NearestStation? NearestStation = null,
    Guid? CoverPhotoId = null,
    IReadOnlyList<Guid>? PhotoIds = null,
    int? DistanceFromPointM = null,
    string ForGender = "unknown",
    MapPoint? ApproximateLocation = null);

/// <summary>
/// A point for a map. Of a listing it is the centre of its public grid cell (<see cref="PublicPointGrid"/>), never the
/// building, and absent when the property may be one household's own home: such ads name only the town (T-23).
/// </summary>
public sealed record MapPoint(double Latitude, double Longitude);

/// <summary>
/// The nearest open station (MRT_SEARCH_DESIGN.md §4): among the selected stations when stations or lines are given,
/// otherwise among all stations within the configured maximum. Straight-line distance, rounded for display
/// (<c>Search:Location:DistanceDisplayStepMeters</c>). <c>LineColours</c> pairs with <c>Codes</c>; null when a line
/// has not reached the replica yet. <c>DistanceM</c> is null when the ad names only the town (K-229).
/// </summary>
public sealed record NearestStation(int StationId, string NameEn, string? NameMy, IReadOnlyList<string> Codes, IReadOnlyList<string?> LineColours, int? DistanceM, MapPoint? Location = null);

/// <summary>Location inputs resolved against the replicated master data: the postal code's point and the local date.</summary>
public sealed record ResolvedLocation(DateOnly Today, double? PostalLatitude = null, double? PostalLongitude = null);

public sealed record LocationResolution(IReadOnlyDictionary<string, string[]> Errors, double? PostalLatitude, double? PostalLongitude);

/// <summary>A validated, normalised query for the read model. <c>AsOf</c> is the fixed "now" of the whole page sequence.</summary>
public sealed record ReadModelQuery(SearchFilter Filter, string Sort, DateTimeOffset AsOf, SearchCursor? After, int Limit, ResolvedLocation Location);

public sealed record ReadModelPage(IReadOnlyList<SearchItem> Items, IReadOnlyList<string>? LastKeys, Guid? LastId, bool HasMore);

/// <summary>The search read model (Search.Infrastructure). Only active, visible listings are in it (G-9).</summary>
public interface ISearchReadModel
{
    /// <exception cref="FormatException">The cursor's keys do not fit the sort.</exception>
    Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken);

    Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, ResolvedLocation location, CancellationToken cancellationToken);

    /// <summary>
    /// Checks stations, lines and areas exist (stations open on <paramref name="today"/>) and resolves the postal code
    /// (SEARCH_FILTER_SPECIFICATION.md §4: inactive or unknown IDs are a 400).
    /// </summary>
    Task<LocationResolution> ResolveLocationAsync(string countryCode, LocationFilter location, DateOnly today, CancellationToken cancellationToken);
}

/// <summary>One listing as search shows it.</summary>
public interface IListingLookup
{
    /// <summary>Null when search does not show the listing (not live, expired or not indexed yet).</summary>
    Task<SearchItem?> FindAsync(Guid listingId, CancellationToken cancellationToken);
}

public enum SearchOutcome
{
    Ok,
    InvalidFilter,
    InvalidCursor,
    StaleCursor,
}

public sealed record SearchPage(IReadOnlyList<SearchItem> Items, string? NextCursor, string Sort, DateTimeOffset AsOf);

public sealed record SearchResult(SearchOutcome Outcome, SearchPage? Page, IReadOnlyDictionary<string, string[]>? Errors)
{
    public static SearchResult Invalid(IReadOnlyDictionary<string, string[]> errors) => new(SearchOutcome.InvalidFilter, null, errors);
}

public sealed record CountResult(SearchOutcome Outcome, long Count, IReadOnlyDictionary<string, string[]>? Errors);

public sealed class SearchService(ISearchReadModel readModel, SearchOptions options, SearchCursorProtector cursors, TimeProvider clock, SearchStatisticsRecorder? statistics = null)
{
    /// <param name="counted">False for pages that search by themselves, so they do not count as someone's search (ADR-0024).</param>
    public async Task<SearchResult> SearchAsync(SearchFilter filter, string? cursor, int? pageSize, CancellationToken cancellationToken, bool counted = true)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var errors = SearchFilterValidator.Validate(filter, options);
        if (pageSize is { } size && (size < 1 || size > options.MaxPageSize))
        {
            errors = new Dictionary<string, string[]>(errors, StringComparer.Ordinal) { ["pageSize"] = [$"Must be between 1 and {options.MaxPageSize}."] };
        }

        if (errors.Count > 0)
        {
            return SearchResult.Invalid(errors);
        }

        var normalized = SearchFilterValidator.Normalize(filter, options);
        var hash = SearchFilterValidator.Hash(normalized);
        var now = clock.GetUtcNow();
        SearchCursor? after = null;
        if (cursor is not null)
        {
            if (!cursors.TryUnprotect(cursor, out after) || after!.FilterHash != hash || after.Sort != normalized.Sort)
            {
                return new SearchResult(SearchOutcome.InvalidCursor, null, null);
            }

            if (now - after.AsOf > TimeSpan.FromMinutes(options.CursorMaxAgeMinutes) || after.AsOf > now.AddMinutes(1))
            {
                return new SearchResult(SearchOutcome.StaleCursor, null, null);
            }
        }

        var asOf = after?.AsOf ?? now;
        var (location, locationErrors) = await ResolveAsync(normalized, asOf, cancellationToken).ConfigureAwait(false);
        if (locationErrors is not null)
        {
            return SearchResult.Invalid(locationErrors);
        }

        ReadModelPage page;
        try
        {
            page = await readModel.QueryAsync(new ReadModelQuery(normalized, normalized.Sort!, asOf, after, pageSize ?? options.DefaultPageSize, location), cancellationToken).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return new SearchResult(SearchOutcome.InvalidCursor, null, null);
        }

        if (counted && after is null)
        {
            statistics?.Record(normalized, page.Items.Count > 0);
        }

        var next = page.HasMore
            ? cursors.Protect(new SearchCursor(SearchCursorProtector.CurrentVersion, normalized.Sort!, page.LastKeys!, page.LastId!.Value, hash, asOf))
            : null;
        return new SearchResult(SearchOutcome.Ok, new SearchPage(page.Items, next, normalized.Sort!, asOf), null);
    }

    public async Task<CountResult> CountAsync(SearchFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var errors = SearchFilterValidator.Validate(filter, options);
        if (errors.Count > 0)
        {
            return new CountResult(SearchOutcome.InvalidFilter, 0, errors);
        }

        var normalized = SearchFilterValidator.Normalize(filter, options);
        var now = clock.GetUtcNow();
        var (location, locationErrors) = await ResolveAsync(normalized, now, cancellationToken).ConfigureAwait(false);
        if (locationErrors is not null)
        {
            return new CountResult(SearchOutcome.InvalidFilter, 0, locationErrors);
        }

        var count = await readModel.CountAsync(normalized, now, location, cancellationToken).ConfigureAwait(false);
        return new CountResult(SearchOutcome.Ok, count, null);
    }

    private async Task<(ResolvedLocation Location, IReadOnlyDictionary<string, string[]>? Errors)> ResolveAsync(SearchFilter normalized, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(asOf, TimeZoneInfo.FindSystemTimeZoneById(options.Location.TimeZoneId)).DateTime);
        if (normalized.Location is not { } filter || (filter.Stations is null && filter.Lines is null && filter.Areas is null && filter.PostalCode is null))
        {
            return (new ResolvedLocation(today), null);
        }

        var resolution = await readModel.ResolveLocationAsync(normalized.Country!, filter, today, cancellationToken).ConfigureAwait(false);
        return resolution.Errors.Count > 0
            ? (new ResolvedLocation(today), resolution.Errors)
            : (new ResolvedLocation(today, resolution.PostalLatitude, resolution.PostalLongitude), null);
    }
}
