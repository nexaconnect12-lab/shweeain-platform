namespace ShweEain.Search.Application;

public sealed record StationLineSuggestion(string LineCode, string StationCode, string? Colour);

/// <summary>One station for the MRT picker (MRT_SEARCH_DESIGN.md §5): interchanges carry every line.</summary>
public sealed record StationSuggestion(int StationId, string NameEn, string? NameMy, IReadOnlyList<StationLineSuggestion> Lines)
{
    public bool IsInterchange => Lines.Count > 1;
}

public sealed record TransitLineSummary(string Code, string TransportType, string Colour, string NameEn, string? NameMy, int SortOrder);

/// <summary>Replicated stations and lines (Search.Infrastructure). Only stations open on <c>today</c> are suggested.</summary>
public interface ITransitDirectory
{
    Task<IReadOnlyList<StationSuggestion>> SuggestStationsAsync(string countryCode, string query, DateOnly today, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<TransitLineSummary>> ListLinesAsync(string countryCode, CancellationToken cancellationToken);
}

/// <summary>Station autocomplete and line list for the MRT picker (<c>GET /search/v1/transit/…</c>).</summary>
public sealed class TransitService(ITransitDirectory directory, SearchOptions options, TimeProvider clock)
{
    public const int MaxQueryLength = 40;
    public const int MaxSuggestions = 20;

    /// <summary>Returns <c>null</c> when the input is invalid (blank, too long, control characters, bad country or limit).</summary>
    public async Task<IReadOnlyList<StationSuggestion>?> SuggestStationsAsync(string? country, string? query, int? limit, CancellationToken cancellationToken)
    {
        var q = query?.Trim();
        var code = Country(country);
        if (code is null || string.IsNullOrEmpty(q) || q.Length > MaxQueryLength || q.Any(char.IsControl) || limit is < 1 or > MaxSuggestions)
        {
            return null;
        }

        var zone = TimeZoneInfo.FindSystemTimeZoneById(options.Location.TimeZoneId);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        return await directory.SuggestStationsAsync(code, q, today, limit ?? 10, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransitLineSummary>?> ListLinesAsync(string? country, CancellationToken cancellationToken) =>
        Country(country) is { } code ? await directory.ListLinesAsync(code, cancellationToken).ConfigureAwait(false) : null;

    private string? Country(string? country)
    {
        var code = country ?? options.DefaultCountryCode;
        return code.Length == 2 && code.All(char.IsAsciiLetterUpper) ? code : null;
    }
}
