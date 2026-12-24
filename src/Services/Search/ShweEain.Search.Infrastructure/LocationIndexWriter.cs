using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// SQL shared by the listing and location writers for derived data: listing ↔ station distances and the listing's
/// area. Writers that change stations or postal areas take an exclusive transaction lock, listing writers a shared one,
/// so a station move and a listing upsert can never both miss each other's rows (MRT_SEARCH_DESIGN.md §2).
/// </summary>
internal static class DerivedLocation
{
    private const long LockKey = 0x5345_4152_4C4F_4344; // "SEARLOCD"

    public static Task LockSharedAsync(SearchDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared({LockKey})", cancellationToken);

    public static Task LockExclusiveAsync(SearchDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockKey})", cancellationToken);

    /// <summary>Recomputes the listing's distances to every station (open or not; openness is checked at query time).</summary>
    public static async Task RefreshListingAsync(SearchDbContext db, Guid listingId, int maxMeters, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"""
            UPDATE search.room_listing_index r
            SET area_id = (SELECT p.area_id FROM search.postal_point p WHERE p.country_code = r.country_code AND p.postal_code = r.postal_code)
            WHERE r.listing_id = {listingId}
            """, cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"DELETE FROM search.listing_station_distance WHERE listing_id = {listingId}", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.listing_station_distance (station_id, distance_m, listing_id)
            SELECT s.station_id, round(ST_Distance(r.location, s.location))::int, r.listing_id
            FROM search.room_listing_index r
            JOIN search.transit_station s ON s.country_code = r.country_code AND ST_DWithin(r.location, s.location, {maxMeters + 0.5})
            WHERE r.listing_id = {listingId}
            """, cancellationToken).ConfigureAwait(false);
    }

    public static Task RemoveListingAsync(SearchDbContext db, Guid listingId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"DELETE FROM search.listing_station_distance WHERE listing_id = {listingId}", cancellationToken);
}

/// <summary>Applies replicated location records; a write applies only when its version is newer than the stored one.</summary>
internal sealed class LocationIndexWriter(SearchDbContext db, IOptions<SearchIndexerOptions> options) : ILocationIndexWriter
{
    public async Task<IndexOutcome> UpsertAreaAsync(string countryCode, AreaContract area, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(area);
        var rows = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.area (area_id, country_code, key, type, parent_id, name_en, name_my, last_version)
            VALUES ({area.AreaId}, {countryCode}, {area.Key}, {area.Type}, {area.ParentId}, {area.Name.En}, {area.Name.My}, {version})
            ON CONFLICT (area_id) DO UPDATE SET country_code = EXCLUDED.country_code, key = EXCLUDED.key, type = EXCLUDED.type,
              parent_id = EXCLUDED.parent_id, name_en = EXCLUDED.name_en, name_my = EXCLUDED.name_my, last_version = EXCLUDED.last_version
            WHERE search.area.last_version < EXCLUDED.last_version
            """, cancellationToken).ConfigureAwait(false);
        return rows > 0 ? IndexOutcome.Applied : IndexOutcome.Stale;
    }

    public async Task<IndexOutcome> UpsertLineAsync(string countryCode, TransitLineContract line, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        var rows = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.transit_line (country_code, code, line_id, transport_type, colour, name_en, name_my, sort_order, last_version)
            VALUES ({countryCode}, {line.Code}, {line.LineId}, {line.TransportType}, {line.Colour}, {line.Name.En}, {line.Name.My}, {line.SortOrder}, {version})
            ON CONFLICT (country_code, code) DO UPDATE SET line_id = EXCLUDED.line_id, transport_type = EXCLUDED.transport_type,
              colour = EXCLUDED.colour, name_en = EXCLUDED.name_en, name_my = EXCLUDED.name_my, sort_order = EXCLUDED.sort_order,
              last_version = EXCLUDED.last_version
            WHERE search.transit_line.last_version < EXCLUDED.last_version
            """, cancellationToken).ConfigureAwait(false);
        return rows > 0 ? IndexOutcome.Applied : IndexOutcome.Stale;
    }

    public async Task<IndexOutcome> UpsertStationAsync(string countryCode, TransitStationContract station, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(station);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await DerivedLocation.LockExclusiveAsync(db, cancellationToken).ConfigureAwait(false);
        var rows = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.transit_station (station_id, country_code, key, name_en, name_my, location, opened_on, closed_on, last_version)
            VALUES ({station.StationId}, {countryCode}, {station.Key}, {station.Name.En}, {station.Name.My},
              ST_SetSRID(ST_MakePoint({station.Point.Longitude}, {station.Point.Latitude}), 4326)::geography, {station.OpenedOn}, {station.ClosedOn}, {version})
            ON CONFLICT (station_id) DO UPDATE SET country_code = EXCLUDED.country_code, key = EXCLUDED.key, name_en = EXCLUDED.name_en,
              name_my = EXCLUDED.name_my, location = EXCLUDED.location, opened_on = EXCLUDED.opened_on, closed_on = EXCLUDED.closed_on,
              last_version = EXCLUDED.last_version
            WHERE search.transit_station.last_version < EXCLUDED.last_version
            """, cancellationToken).ConfigureAwait(false);
        if (rows == 0)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return IndexOutcome.Stale;
        }

        await db.Database.ExecuteSqlAsync($"DELETE FROM search.transit_station_line WHERE station_id = {station.StationId}", cancellationToken).ConfigureAwait(false);
        foreach (var line in station.Lines)
        {
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO search.transit_station_line (station_id, line_code, station_code, sequence)
                VALUES ({station.StationId}, {line.LineCode}, {line.StationCode}, {line.Sequence})
                """, cancellationToken).ConfigureAwait(false);
        }

        var max = options.Value.StationDistanceMeters + 0.5; // distances are rounded: 2000.4 m is stored as 2000 and must match "≤ 2000"
        await db.Database.ExecuteSqlAsync($"DELETE FROM search.listing_station_distance WHERE station_id = {station.StationId}", cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.listing_station_distance (station_id, distance_m, listing_id)
            SELECT s.station_id, round(ST_Distance(r.location, s.location))::int, r.listing_id
            FROM search.transit_station s
            JOIN search.room_listing_index r ON r.country_code = s.country_code AND ST_DWithin(r.location, s.location, {max})
            WHERE s.station_id = {station.StationId}
            """, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return IndexOutcome.Applied;
    }

    public async Task<IndexOutcome> UpsertPostalPointAsync(string countryCode, PostalPointContract postal, long version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(postal);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await DerivedLocation.LockExclusiveAsync(db, cancellationToken).ConfigureAwait(false);
        var rows = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.postal_point (country_code, postal_code, location, area_id, last_version)
            VALUES ({countryCode}, {postal.PostalCode}, ST_SetSRID(ST_MakePoint({postal.Point.Longitude}, {postal.Point.Latitude}), 4326)::geography, {postal.AreaId}, {version})
            ON CONFLICT (country_code, postal_code) DO UPDATE SET location = EXCLUDED.location, area_id = EXCLUDED.area_id, last_version = EXCLUDED.last_version
            WHERE search.postal_point.last_version < EXCLUDED.last_version
            """, cancellationToken).ConfigureAwait(false);
        if (rows > 0)
        {
            await db.Database.ExecuteSqlAsync($"""
                UPDATE search.room_listing_index SET area_id = {postal.AreaId}
                WHERE country_code = {countryCode} AND postal_code = {postal.PostalCode} AND area_id IS DISTINCT FROM {postal.AreaId}
                """, cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return rows > 0 ? IndexOutcome.Applied : IndexOutcome.Stale;
    }
}
