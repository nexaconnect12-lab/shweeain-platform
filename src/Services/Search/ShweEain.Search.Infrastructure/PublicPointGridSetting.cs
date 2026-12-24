using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// The public point grid the read model was built with (K-33/K-42), recorded in <c>search.index_setting</c> as
/// <c>public_point_cell_meters</c>. The migration <c>PublicPointGrid</c> snapped the rows indexed before this rule to
/// 150 m cells and recorded 150. When the indexer starts with another <c>SearchIndexer:PublicPointCellMeters</c>, it
/// re-snaps every stored point to the new grid in short batches (under the shared derived-location lock, like the radius
/// adjustment) and recomputes the station distances of the listings it moved, then records the new size. Re-snapping a
/// cell centre never reveals more than the old cell; <c>rebuild-search-index</c> computes the cells from the exact points
/// again. The Search API is not ready while its minimum point radius is below the recorded cell size.
/// </summary>
internal static class PublicPointGridSetting
{
    public const string SettingName = "public_point_cell_meters";
    private const int Batch = 1000;

    /// <summary>Returns the number of re-snapped listings, or null when the recorded grid already matches.</summary>
    public static async Task<int?> EnsureAsync(SearchDbContext db, int cellMeters, int stationDistanceMeters, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (await ReadAsync(db, cancellationToken).ConfigureAwait(false) == cellMeters)
        {
            return null;
        }

        db.Database.SetCommandTimeout(timeout);
        var moved = 0;
        var after = Guid.Empty;
        while (true)
        {
            var rows = await db.Database.SqlQuery<StoredPoint>($"""
                SELECT listing_id AS "ListingId", aggregate_version AS "Version", ST_Y(location::geometry) AS "Latitude", ST_X(location::geometry) AS "Longitude"
                FROM search.room_listing_index WHERE listing_id > {after} ORDER BY listing_id LIMIT {Batch}
                """).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (rows.Count == 0)
            {
                break;
            }

            moved += await ResnapAsync(db, rows, cellMeters, stationDistanceMeters, cancellationToken).ConfigureAwait(false);
            after = rows[^1].ListingId;
        }

        var value = cellMeters.ToString(CultureInfo.InvariantCulture);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.index_setting (name, value, updated_at) VALUES ({SettingName}, {value}, now())
            ON CONFLICT (name) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at
            """, cancellationToken).ConfigureAwait(false);
        return moved;
    }

    /// <summary>
    /// One batch in one transaction. A row changed by the listing writer since it was read (another aggregate version) is
    /// left alone: the writer already stored it on the configured grid.
    /// </summary>
    private static async Task<int> ResnapAsync(SearchDbContext db, IReadOnlyList<StoredPoint> rows, int cellMeters, int stationDistanceMeters, CancellationToken cancellationToken)
    {
        var snapped = rows.Select(r => (Row: r, Point: PublicPointGrid.Snap(r.Latitude, r.Longitude, cellMeters)))
            .Where(x => x.Point.Latitude != x.Row.Latitude || x.Point.Longitude != x.Row.Longitude)
            .ToList();
        if (snapped.Count == 0)
        {
            return 0;
        }

        var ids = snapped.Select(x => x.Row.ListingId).ToArray();
        var versions = snapped.Select(x => x.Row.Version).ToArray();
        var latitudes = snapped.Select(x => x.Point.Latitude).ToArray();
        var longitudes = snapped.Select(x => x.Point.Longitude).ToArray();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await DerivedLocation.LockSharedAsync(db, ct).ConfigureAwait(false);
            var updated = await db.Database.SqlQuery<Guid>($"""
                UPDATE search.room_listing_index r SET location = ST_SetSRID(ST_MakePoint(t.lon, t.lat), 4326)::geography
                FROM unnest({ids}, {versions}, {latitudes}, {longitudes}) AS t(id, version, lat, lon)
                WHERE r.listing_id = t.id AND r.aggregate_version = t.version
                RETURNING r.listing_id AS "Value"
                """).ToListAsync(ct).ConfigureAwait(false);
            if (updated.Count > 0)
            {
                var moved = updated.ToArray();
                await db.Database.ExecuteSqlAsync($"DELETE FROM search.listing_station_distance WHERE listing_id = ANY({moved})", ct).ConfigureAwait(false);
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO search.listing_station_distance (station_id, distance_m, listing_id)
                    SELECT s.station_id, round(ST_Distance(r.location, s.location))::int, r.listing_id
                    FROM search.room_listing_index r
                    JOIN search.transit_station s ON s.country_code = r.country_code AND ST_DWithin(r.location, s.location, {stationDistanceMeters + 0.5})
                    WHERE r.listing_id = ANY({moved})
                    """, ct).ConfigureAwait(false);
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return updated.Count;
        }, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<int?> ReadAsync(SearchDbContext db, CancellationToken cancellationToken)
    {
        var value = await db.IndexSettings.AsNoTracking().Where(s => s.Name == SettingName).Select(s => s.Value).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var meters) ? meters : null;
    }

    private sealed record StoredPoint(Guid ListingId, long Version, double Latitude, double Longitude);
}

/// <summary>
/// Search API readiness: unhealthy while <c>Search:Location:MinPointRadiusMeters</c> is below the recorded public point
/// cell size, since a smaller circle would claim a precision the read model does not have (K-42).
/// </summary>
internal sealed class PublicPointGridHealthCheck(SearchDataSource dataSource, SearchOptions options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        await using var command = dataSource.Value.CreateCommand("SELECT value FROM search.index_setting WHERE name = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = PublicPointGridSetting.SettingName });
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var cell))
        {
            // The migration records the grid; without it the schema predates PublicPointGrid and may hold exact points.
            return new HealthCheckResult(context.Registration.FailureStatus, "No public point grid recorded: run the search migrations (PublicPointGrid).");
        }

        return options.Location.MinPointRadiusMeters >= cell
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus,
                $"Search:Location:MinPointRadiusMeters ({options.Location.MinPointRadiusMeters}) is below the public point cell size ({cell}); raise it to at least the cell size.");
    }
}
