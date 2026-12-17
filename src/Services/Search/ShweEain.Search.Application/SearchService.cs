namespace ShweEain.Search.Application;

/// <summary>One search result (no contact data, no advertiser ID). Enum values are snake_case; null means unknown.</summary>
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
    decimal? Score);

/// <summary>A validated, normalised query for the read model. <c>AsOf</c> is the fixed "now" of the whole page sequence.</summary>
public sealed record ReadModelQuery(SearchFilter Filter, string Sort, DateTimeOffset AsOf, SearchCursor? After, int Limit);

public sealed record ReadModelPage(IReadOnlyList<SearchItem> Items, IReadOnlyList<string>? LastKeys, Guid? LastId, bool HasMore);

/// <summary>The search read model (Search.Infrastructure). Only active, visible listings are in it (G-9).</summary>
public interface ISearchReadModel
{
    /// <exception cref="FormatException">The cursor's keys do not fit the sort.</exception>
    Task<ReadModelPage> QueryAsync(ReadModelQuery query, CancellationToken cancellationToken);

    Task<long> CountAsync(SearchFilter filter, DateTimeOffset asOf, CancellationToken cancellationToken);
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

public sealed class SearchService(ISearchReadModel readModel, SearchOptions options, SearchCursorProtector cursors, TimeProvider clock)
{
    public async Task<SearchResult> SearchAsync(SearchFilter filter, string? cursor, int? pageSize, CancellationToken cancellationToken)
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
        ReadModelPage page;
        try
        {
            page = await readModel.QueryAsync(new ReadModelQuery(normalized, normalized.Sort!, asOf, after, pageSize ?? options.DefaultPageSize), cancellationToken).ConfigureAwait(false);
        }
        catch (FormatException)
        {
            return new SearchResult(SearchOutcome.InvalidCursor, null, null);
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

        var count = await readModel.CountAsync(SearchFilterValidator.Normalize(filter, options), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return new CountResult(SearchOutcome.Ok, count, null);
    }
}
