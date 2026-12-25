using Microsoft.EntityFrameworkCore;
using ShweEain.Location.Application;
using ShweEain.Location.Domain;
using ShweEain.Location.Infrastructure.Persistence;

namespace ShweEain.Location.Infrastructure;

internal sealed class LocationQueries(LocationDbContext db) : ILocationQueries
{
    public Task<Country?> FindCountryAsync(string countryCode, CancellationToken cancellationToken) =>
        db.Countries.AsNoTracking().SingleOrDefaultAsync(c => c.Code == countryCode, cancellationToken);

    public Task<PostalAddress?> FindPostalAddressAsync(string countryCode, string postalCode, CancellationToken cancellationToken) =>
        db.PostalAddresses.AsNoTracking()
            .SingleOrDefaultAsync(p => p.CountryCode == countryCode && p.PostalCode == postalCode, cancellationToken);

    public async Task<IReadOnlyList<NearbyStationDto>> FindNearbyStationsAsync(
        string countryCode, GeoPoint point, int radiusMeters, DateOnly onDate, int limit, CancellationToken cancellationToken)
    {
        // ST_DWithin uses the GiST index on location; distances are straight-line metres on the spheroid.
        // The radius is inclusive (a station exactly at the radius is returned).
        var nearest = await db.Database.SqlQuery<NearbyRow>($"""
            SELECT s.id AS station_id, s.name_en, s.name_my,
                   round(ST_Distance(s.location, p.pt))::int AS distance_m
            FROM location.transit_station s,
                 (SELECT ST_SetSRID(ST_MakePoint({point.Longitude}, {point.Latitude}), 4326)::geography AS pt) p
            WHERE s.country_code = {countryCode}
              AND s.opened_on <= {onDate} AND (s.closed_on IS NULL OR s.closed_on > {onDate})
              AND ST_DWithin(s.location, p.pt, {(double)radiusMeters})
            ORDER BY ST_Distance(s.location, p.pt), s.id
            LIMIT {limit}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);

        if (nearest.Count == 0)
        {
            return [];
        }

        var ids = nearest.Select(n => n.StationId).ToArray();
        var lines = await db.Set<StationLine>().AsNoTracking()
            .Where(l => ids.Contains(l.StationId))
            .OrderBy(l => l.Line.SortOrder)
            .Select(l => new { l.StationId, l.Line.Code, l.StationCode, l.Line.Colour })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var byStation = lines.ToLookup(l => l.StationId, l => new StationLineDto(l.Code, l.StationCode, l.Colour));
        return [.. nearest.Select(n => new NearbyStationDto(n.StationId, new NameDto(n.NameEn, n.NameMy), [.. byStation[n.StationId]], n.DistanceM))];
    }

    public async Task<IReadOnlyList<StationDto>> FindOpenStationsAsync(string countryCode, IReadOnlyCollection<int> stationIds, DateOnly onDate, CancellationToken cancellationToken)
    {
        var ids = stationIds.Distinct().ToArray();
        var stations = await db.Set<TransitStation>().AsNoTracking()
            .Where(s => ids.Contains(s.Id) && s.CountryCode == countryCode && s.OpenedOn <= onDate && (s.ClosedOn == null || s.ClosedOn > onDate))
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Name })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (stations.Count == 0)
        {
            return [];
        }

        var found = stations.Select(s => s.Id).ToArray();
        var lines = await db.Set<StationLine>().AsNoTracking()
            .Where(l => found.Contains(l.StationId))
            .OrderBy(l => l.Line.SortOrder)
            .Select(l => new { l.StationId, l.Line.Code, l.StationCode, l.Line.Colour })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var byStation = lines.ToLookup(l => l.StationId, l => new StationLineDto(l.Code, l.StationCode, l.Colour));
        return [.. stations.Select(s => new StationDto(s.Id, NameDto.From(s.Name), [.. byStation[s.Id]]))];
    }

    public async Task<IReadOnlyList<string>> FindLineCodesAsync(string countryCode, CancellationToken cancellationToken) =>
        await db.Set<TransitLine>().AsNoTracking()
            .Where(l => l.CountryCode == countryCode)
            .OrderBy(l => l.SortOrder)
            .Select(l => l.Code)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AreaDto>> FindAreasAsync(string countryCode, CancellationToken cancellationToken) =>
        [.. (await db.Set<Area>().AsNoTracking().Where(a => a.CountryCode == countryCode).OrderBy(a => a.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(a => new AreaDto(a.Id, a.Type, NameDto.From(a.Name), a.ParentId))];

    private sealed record NearbyRow
    {
        [System.ComponentModel.DataAnnotations.Schema.Column("station_id")]
        public int StationId { get; init; }

        [System.ComponentModel.DataAnnotations.Schema.Column("name_en")]
        public required string NameEn { get; init; }

        [System.ComponentModel.DataAnnotations.Schema.Column("name_my")]
        public string? NameMy { get; init; }

        [System.ComponentModel.DataAnnotations.Schema.Column("distance_m")]
        public int DistanceM { get; init; }
    }
}
