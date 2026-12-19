namespace ShweEain.Search.Application;

/// <summary>One searchable listing for the website's sitemap: its ID and when its index row last changed.</summary>
public sealed record SitemapEntry(Guid ListingId, DateTimeOffset UpdatedAt);

public sealed record SitemapPage(IReadOnlyList<SitemapEntry> Items, int Page, int PageCount, int PageSize);

/// <summary>The searchable listings of a country (the same visibility as search: indexed and not expired).</summary>
public interface ISitemapSource
{
    Task<long> CountAsync(string countryCode, DateTimeOffset asOf, CancellationToken cancellationToken);

    /// <summary>Ordered by listing ID, so pages are stable while nothing changes.</summary>
    Task<IReadOnlyList<SitemapEntry>> ListAsync(string countryCode, DateTimeOffset asOf, int offset, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Pages of public listing IDs for the website sitemap (<c>GET /search/v1/sitemap/listings</c>, FR-WEB-01). Only what
/// search shows is listed, so removed, expired and never-published listings are never offered for indexing (FR-WEB-03).
/// </summary>
public sealed class SitemapService(ISitemapSource source, SearchOptions options, TimeProvider clock)
{
    /// <summary>Returns <c>null</c> for an invalid country or a negative page; a page past the end is empty.</summary>
    public async Task<SitemapPage?> GetPageAsync(string? country, int? page, CancellationToken cancellationToken)
    {
        var code = country ?? options.DefaultCountryCode;
        var number = page ?? 0;
        if (code.Length != 2 || !code.All(char.IsAsciiLetterUpper) || number < 0)
        {
            return null;
        }

        var asOf = clock.GetUtcNow();
        var size = options.SitemapPageSize;
        var total = await source.CountAsync(code, asOf, cancellationToken).ConfigureAwait(false);
        var pageCount = (int)Math.Max(1, (total + size - 1) / size);
        var items = total == 0 || number >= pageCount
            ? []
            : await source.ListAsync(code, asOf, number * size, size, cancellationToken).ConfigureAwait(false);
        return new SitemapPage(items, number, pageCount, size);
    }
}