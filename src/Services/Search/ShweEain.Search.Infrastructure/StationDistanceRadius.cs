using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;
using ShweEain.Search.Application;
using ShweEain.Search.Infrastructure.Persistence;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// The precompute radius of <c>search.listing_station_distance</c> (K-41). The indexer records the radius it built the
/// distances with in <c>search.index_setting</c>; when its configured radius differs (or none is recorded) it adjusts the
/// distances in short batches under the shared derived-location lock, in the background while it keeps consuming, so
/// hides and other events are never held up by a long recompute. Shrinking records the new radius first, then deletes
/// the rows beyond it; growing adds the missing rows station by station, then records the new radius. The Search API is
/// not ready while it allows a larger distance than the recorded radius. One radius per deployment: two indexers with
/// different radii would each write their own.
/// </summary>
internal static class StationDistanceRadius
{
    public const string SettingName = "station_distance_meters";
    private const int DeleteBatch = 20_000;

    /// <summary>Returns true when the distances were adjusted.</summary>
    public static async Task<bool> EnsureAsync(SearchDbContext db, int meters, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var recorded = await ReadAsync(db, cancellationToken).ConfigureAwait(false);
        if (recorded == meters)
        {
            return false;
        }

        db.Database.SetCommandTimeout(timeout);
        if (recorded > meters)
        {
            await RecordAsync(db, meters, cancellationToken).ConfigureAwait(false);
        }

        while (await InSharedLockAsync(db, ct => db.Database.ExecuteSqlAsync($"""
            DELETE FROM search.listing_station_distance WHERE ctid IN (
                SELECT ctid FROM search.listing_station_distance WHERE distance_m > {meters} LIMIT {DeleteBatch})
            """, ct), cancellationToken).ConfigureAwait(false) > 0)
        {
        }

        if (recorded is null || recorded < meters)
        {
            var stations = await db.Database.SqlQuery<int>($"SELECT station_id AS \"Value\" FROM search.transit_station ORDER BY station_id")
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var station in stations)
            {
                await InSharedLockAsync(db, ct => db.Database.ExecuteSqlAsync($"""
                    INSERT INTO search.listing_station_distance (station_id, distance_m, listing_id)
                    SELECT s.station_id, round(ST_Distance(r.location, s.location))::int, r.listing_id
                    FROM search.transit_station s
                    JOIN search.room_listing_index r ON r.country_code = s.country_code AND ST_DWithin(r.location, s.location, {meters + 0.5})
                    WHERE s.station_id = {station}
                    ON CONFLICT DO NOTHING
                    """, ct), cancellationToken).ConfigureAwait(false);
            }

            await RecordAsync(db, meters, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private static async Task<int> InSharedLockAsync(SearchDbContext db, Func<CancellationToken, Task<int>> work, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            await DerivedLocation.LockSharedAsync(db, ct).ConfigureAwait(false);
            var rows = await work(ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return rows;
        }, cancellationToken).ConfigureAwait(false);
    }

    private static Task<int> RecordAsync(SearchDbContext db, int meters, CancellationToken cancellationToken)
    {
        var value = meters.ToString(CultureInfo.InvariantCulture);
        return db.Database.ExecuteSqlAsync($"""
            INSERT INTO search.index_setting (name, value, updated_at) VALUES ({SettingName}, {value}, now())
            ON CONFLICT (name) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at
            """, cancellationToken);
    }
    public static async Task<int?> ReadAsync(SearchDbContext db, CancellationToken cancellationToken)
    {
        var value = await db.IndexSettings.AsNoTracking().Where(s => s.Name == SettingName).Select(s => s.Value).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var meters) ? meters : null;
    }
}

/// <summary>Search API readiness: unhealthy while <c>Search:Location:MaxStationDistanceMeters</c> exceeds the recorded radius.</summary>
internal sealed class StationDistanceRadiusHealthCheck(SearchDataSource dataSource, SearchOptions options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        await using var command = dataSource.Value.CreateCommand("SELECT value FROM search.index_setting WHERE name = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = StationDistanceRadius.SettingName });
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var recorded))
        {
            // Before the indexer's first start there are no distances at all; nothing can be cut off yet.
            return HealthCheckResult.Healthy("No station distance radius recorded yet.");
        }

        return options.Location.MaxStationDistanceMeters <= recorded
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus,
                $"Search:Location:MaxStationDistanceMeters ({options.Location.MaxStationDistanceMeters}) exceeds the indexer's station distance radius ({recorded}); raise SearchIndexer:StationDistanceMeters first.");
    }
}
