using Microsoft.EntityFrameworkCore;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>What the prefilter knows about one listing; <c>StationMeters</c> holds every station with a stored distance.</summary>
internal sealed record PrefilterListing(string CountryCode, string PriceBasis, decimal PriceAmount, IReadOnlyDictionary<int, int> StationMeters);

/// <summary>
/// Drops, in memory, stored filters that cannot return any of a few listings, before the rest run as SQL. Planning one
/// SQL branch per filter is what alert matching costs (K-121), and most saved searches name a price and stations far
/// from a given listing. It may only say "no" when the SQL would too: price, country and the distance to the selected
/// stations; every other condition, opening dates included, is left to the SQL, which stays the only rule.
/// </summary>
internal sealed class MatchPrefilter(IReadOnlyCollection<PrefilterListing> listings, IReadOnlyDictionary<string, int[]> stationsByLine, int defaultDistanceMeters)
{
    public static async Task<MatchPrefilter> LoadAsync(SearchDbContext db, Guid[] listingIds, SearchOptions options, CancellationToken cancellationToken)
    {
        var rows = await db.Listings.AsNoTracking().Where(l => listingIds.Contains(l.ListingId))
            .Select(l => new { l.ListingId, l.CountryCode, l.PriceBasis, l.PriceAmount }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var distances = (await db.StationDistances.AsNoTracking().Where(d => listingIds.Contains(d.ListingId))
            .Select(d => new { d.ListingId, d.StationId, d.DistanceM }).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(d => d.ListingId);
        var lines = await db.StationLines.AsNoTracking().Select(l => new { l.LineCode, l.StationId }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new MatchPrefilter(
            [.. rows.Select(r => new PrefilterListing(r.CountryCode, r.PriceBasis, r.PriceAmount, distances[r.ListingId].GroupBy(d => d.StationId).ToDictionary(g => g.Key, g => g.Min(d => d.DistanceM))))],
            lines.GroupBy(l => l.LineCode, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(l => l.StationId).ToArray(), StringComparer.Ordinal),
            options.Location.DefaultStationDistanceMeters);
    }

    /// <summary>False only when the filter returns none of the listings.</summary>
    public bool CouldMatch(SearchFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);

        // Areas, a postal code or a point add listings besides the stations (§3.1), so only a pure station filter counts.
        var location = filter.Location;
        HashSet<int>? stations = null;
        if (location is { Stations.Count: > 0 } or { Lines.Count: > 0 } && location is { PostalCode: null, Point: null } && location.Areas is not { Count: > 0 })
        {
            stations = [.. location.Stations ?? [], .. (location.Lines ?? []).SelectMany(l => stationsByLine.GetValueOrDefault(l) ?? [])];
        }

        var maxDistance = location?.MaxDistanceM ?? defaultDistanceMeters;
        return listings.Any(l =>
            (filter.Country is null || filter.Country == l.CountryCode)
            && (filter.Price is not { Basis: { } basis } price || (basis == l.PriceBasis && !(price.Min > l.PriceAmount) && !(price.Max < l.PriceAmount)))
            && (stations is null || stations.Any(s => l.StationMeters.TryGetValue(s, out var meters) && meters <= maxDistance)));
    }
}
