using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Replaces the Phase 15 in-memory matcher (K-114): every active request in the market whose price could fit is checked
/// through the search WHERE builder, in chunks, newest first, up to <see cref="AlertOptions.WantedMatchMaxScan"/> requests
/// (a cost bound; the in-memory scan was 500).
/// </summary>
internal sealed class SqlWantedMatchQuery(SearchDbContext db, SqlSearchReadModel readModel, SearchOptions searchOptions, AlertOptions options, TimeProvider clock) : IWantedMatchQuery
{
    public async Task<IReadOnlyList<Guid>?> MatchListingAsync(Guid advertiserId, Guid listingId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var listing = await db.Listings.AsNoTracking()
            .Where(x => x.ListingId == listingId && x.ExpiresAt > now)
            .Select(x => new { x.AdvertiserId, x.CountryCode, x.PriceBasis, x.PriceAmount })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (listing is null || listing.AdvertiserId != advertiserId)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(searchOptions.Location.TimeZoneId)).DateTime);
        var prefilter = await MatchPrefilter.LoadAsync(db, [listingId], searchOptions, cancellationToken).ConfigureAwait(false);
        var matches = new List<Guid>();
        var (afterPublished, afterId) = (DateTimeOffset.MaxValue, Guid.Empty);
        var scanned = 0;
        while (matches.Count < options.WantedMatchLimit && scanned < options.WantedMatchMaxScan)
        {
            var chunk = await db.Database.SqlQuery<Candidate>($"""
                SELECT w.request_id AS "RequestId", w.owner_id AS "OwnerId", w.filter::text AS "Filter", w.published_at AS "PublishedAt"
                FROM search.wanted_request w
                WHERE w.active AND w.expires_at > {now} AND w.country_code = {listing.CountryCode} AND w.owner_id <> {advertiserId}
                  AND (w.price_basis IS NULL OR w.price_basis = {listing.PriceBasis}) AND (w.price_max IS NULL OR w.price_max >= {listing.PriceAmount})
                  AND NOT EXISTS (SELECT 1 FROM search.user_block b WHERE b.user_id = {advertiserId} AND b.blocked_advertiser_id = w.owner_id)
                  AND NOT EXISTS (SELECT 1 FROM search.user_block b WHERE b.user_id = w.owner_id AND b.blocked_advertiser_id = {advertiserId})
                  AND (w.published_at, w.request_id) < ({afterPublished}, {afterId})
                ORDER BY w.published_at DESC, w.request_id DESC
                LIMIT {options.MatchChunkSize}
                """).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (chunk.Count == 0)
            {
                break;
            }

            scanned += chunk.Count;
            (afterPublished, afterId) = (chunk[^1].PublishedAt, chunk[^1].RequestId);
            var candidates = chunk.Select(c => (c.RequestId, Filter: JsonSerializer.Deserialize<SearchFilter>(c.Filter, SearchJson.Options)! with { Sort = null }))
                .Where(c => prefilter.CouldMatch(c.Filter)).ToList();
            var filters = candidates.Select(c => (c.Filter, new ResolvedLocation(today))).ToList();
            var fit = (await readModel.MatchAsync(filters, [listingId], now, cancellationToken).ConfigureAwait(false)).Select(m => m.Index).ToHashSet();
            matches.AddRange(candidates.Where((_, i) => fit.Contains(i)).Select(c => c.RequestId));
            if (chunk.Count < options.MatchChunkSize)
            {
                break;
            }
        }

        return matches.Count > options.WantedMatchLimit ? matches[..options.WantedMatchLimit] : matches;
    }

    private sealed record Candidate(Guid RequestId, Guid OwnerId, string Filter, DateTimeOffset PublishedAt);
}
