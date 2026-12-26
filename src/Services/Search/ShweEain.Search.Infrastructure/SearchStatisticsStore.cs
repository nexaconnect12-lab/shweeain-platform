using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>Table <c>search.search_daily_stat</c>: one row per day, kind and place with a number, nothing else (ADR-0024).</summary>
internal sealed class SqlSearchStatisticsStore(SearchDataSource dataSource) : ISearchStatisticsStore
{
    public async Task AddAsync(IReadOnlyCollection<SearchCountDelta> deltas, CancellationToken cancellationToken)
    {
        // One statement, so a failure adds nothing and the counts can be put back. Sorted, so two instances lock in the same order.
        await using var command = dataSource.Value.CreateCommand("""
            INSERT INTO search.search_daily_stat AS s (day, country_code, kind, place, searches)
            SELECT * FROM unnest($1::date[], $2::text[], $3::text[], $4::text[], $5::integer[]) AS t(day, country_code, kind, place, searches)
            ORDER BY day, country_code, kind, place
            ON CONFLICT (day, country_code, kind, place) DO UPDATE SET searches = LEAST(s.searches::bigint + EXCLUDED.searches, 2147483647)::integer
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = deltas.Select(d => d.Day).ToArray() });
        command.Parameters.Add(new NpgsqlParameter { Value = deltas.Select(d => d.Country).ToArray() });
        command.Parameters.Add(new NpgsqlParameter { Value = deltas.Select(d => d.Kind).ToArray() });
        command.Parameters.Add(new NpgsqlParameter { Value = deltas.Select(d => d.Place).ToArray() });
        command.Parameters.Add(new NpgsqlParameter { Value = deltas.Select(d => d.Searches).ToArray() });
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> DeleteBeforeAsync(DateOnly day, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand("DELETE FROM search.search_daily_stat WHERE day < $1");
        command.Parameters.Add(new NpgsqlParameter { Value = day });
        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<SearchCounts> ReadAsync(string country, DateOnly from, DateOnly through, int minimum, int maxPlaces, CancellationToken cancellationToken)
    {
        long total = 0;
        long noResult = 0;
        var days = new List<DaySearches>();
        await using (var command = Command("""
            SELECT day, kind, searches FROM search.search_daily_stat
            WHERE country_code = $1 AND day BETWEEN $2 AND $3 AND kind IN ('total', 'no_result') ORDER BY day
            """))
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var searches = reader.GetInt32(2);
                if (reader.GetString(1) == SearchStatKind.NoResult)
                {
                    noResult += searches;
                    continue;
                }

                total += searches;
                days.Add(new DaySearches(reader.GetFieldValue<DateOnly>(0), searches));
            }
        }

        // Places the read model no longer knows have no name and are left out.
        var places = new List<PlaceSearches>();
        await using (var command = Command("""
            SELECT kind, place, name_en, name_my, searches FROM (
              SELECT c.kind, c.place, COALESCE(s.name_en, l.name_en, a.name_en) AS name_en, COALESCE(s.name_my, l.name_my, a.name_my) AS name_my, c.searches,
                     row_number() OVER (PARTITION BY c.kind ORDER BY c.searches DESC, c.place) AS rank
              FROM (SELECT kind, place, sum(searches)::bigint AS searches FROM search.search_daily_stat
                    WHERE country_code = $1 AND day BETWEEN $2 AND $3 AND kind IN ('station', 'line', 'area')
                    GROUP BY kind, place HAVING sum(searches) >= $4) c
              LEFT JOIN search.transit_station s ON c.kind = 'station' AND s.station_id::text = c.place
              LEFT JOIN search.transit_line l ON c.kind = 'line' AND l.country_code = $1 AND l.code = c.place
              LEFT JOIN search.area a ON c.kind = 'area' AND a.area_id::text = c.place) ranked
            WHERE rank <= $5 AND name_en IS NOT NULL ORDER BY kind, rank
            """))
        {
            command.Parameters.Add(new NpgsqlParameter { Value = (long)minimum });
            command.Parameters.Add(new NpgsqlParameter { Value = (long)maxPlaces });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                places.Add(new PlaceSearches(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt64(4)));
            }
        }

        // Earlier days were not counted, which is not the same as few searches.
        await using var first = dataSource.Value.CreateCommand("SELECT min(day) FROM search.search_daily_stat WHERE country_code = $1 AND kind = 'total'");
        first.Parameters.Add(new NpgsqlParameter { Value = country });
        await using var firstDay = await first.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var countedFrom = await firstDay.ReadAsync(cancellationToken).ConfigureAwait(false) && !firstDay.IsDBNull(0) ? firstDay.GetFieldValue<DateOnly>(0) : (DateOnly?)null;
        return new SearchCounts(days, total, noResult, places, countedFrom);

        NpgsqlCommand Command(string sql)
        {
            var command = dataSource.Value.CreateCommand(sql);
            command.Parameters.Add(new NpgsqlParameter { Value = country });
            command.Parameters.Add(new NpgsqlParameter { Value = from });
            command.Parameters.Add(new NpgsqlParameter { Value = through });
            return command;
        }
    }
}

/// <summary>Writes the counts every <see cref="SearchStatisticsOptions.FlushSeconds"/> and at shutdown, and deletes days past retention.</summary>
internal sealed partial class SearchStatisticsWriter(ISearchStatisticsStore store, SearchStatisticsRecorder recorder, SearchStatisticsOptions options, TimeProvider clock, ILogger<SearchStatisticsWriter> logger) : BackgroundService
{
    private DateOnly? _cleanedOn;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.FlushSeconds), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await FlushAsync(stoppingToken).ConfigureAwait(false);
                await CleanAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown; StopAsync writes the rest.
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal async Task FlushAsync(CancellationToken cancellationToken)
    {
        var deltas = recorder.Drain();
        if (deltas.Count == 0)
        {
            return;
        }

        try
        {
            await store.AddAsync(deltas, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or OperationCanceledException)
        {
            recorder.Restore(deltas);
            LogFailed(ex);
        }
        catch (ObjectDisposedException)
        {
            // The host is already gone (it can be stopped twice at once in tests), logging included: the last counts are lost, and stopping does not fail.
        }
    }

    internal async Task CleanAsync(CancellationToken cancellationToken)
    {
        if (_cleanedOn == recorder.Today)
        {
            return;
        }

        try
        {
            await store.DeleteBeforeAsync(recorder.OldestDay, cancellationToken).ConfigureAwait(false);
            _cleanedOn = recorder.Today;
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The daily search counts could not be written or cleaned up; trying again at the next interval.")]
    private partial void LogFailed(Exception ex);
}
