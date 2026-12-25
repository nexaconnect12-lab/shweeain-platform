using Npgsql;
using NpgsqlTypes;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>
/// Station autocomplete over the replicated stations (MRT_SEARCH_DESIGN.md §5): station-code prefix, English-name prefix,
/// then English or Myanmar name by trigram word similarity. The station set is small (hundreds of rows).
/// </summary>
internal sealed class SqlTransitDirectory(SearchDataSource dataSource, SearchOptions options) : ITransitDirectory
{
    public async Task<IReadOnlyList<StationSuggestion>> SuggestStationsAsync(string countryCode, string query, DateOnly today, int limit, CancellationToken cancellationToken)
    {
        // LIKE patterns are built from the input with its wildcards escaped; the input itself is a parameter.
        var prefix = query.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal) + "%";
        await using var command = dataSource.Value.CreateCommand("""
            WITH matched AS (
              SELECT s.station_id, s.name_en, s.name_my,
                CASE WHEN EXISTS (SELECT 1 FROM search.transit_station_line sl WHERE sl.station_id = s.station_id AND upper(sl.station_code) = upper(@q)) THEN 0
                     WHEN EXISTS (SELECT 1 FROM search.transit_station_line sl WHERE sl.station_id = s.station_id AND sl.station_code ILIKE @prefix) THEN 1
                     WHEN s.name_en ILIKE @prefix THEN 2
                     ELSE 3 END AS rank,
                GREATEST(word_similarity(lower(@q), lower(s.name_en)), COALESCE(word_similarity(@q, s.name_my), 0)) AS similarity
              FROM search.transit_station s
              WHERE s.country_code = @c AND s.opened_on <= @today AND (s.closed_on IS NULL OR s.closed_on > @today))
            SELECT m.station_id, m.name_en, m.name_my,
              ARRAY(SELECT sl.line_code FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = m.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ARRAY(SELECT sl.station_code FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = m.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ARRAY(SELECT COALESCE(tl.colour::text, '') FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = m.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code)
            FROM matched m
            WHERE m.rank < 3 OR m.similarity >= @similarity
            ORDER BY m.rank, m.similarity DESC, m.name_en, m.station_id
            LIMIT @limit
            """);
        command.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Text) { Value = query });
        command.Parameters.Add(new NpgsqlParameter("prefix", NpgsqlDbType.Text) { Value = prefix });
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        command.Parameters.Add(new NpgsqlParameter("today", NpgsqlDbType.Date) { Value = today });
        command.Parameters.Add(new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = limit });
        command.Parameters.Add(new NpgsqlParameter("similarity", NpgsqlDbType.Real) { Value = (float)options.Location.StationNameSimilarity });
        var results = new List<StationSuggestion>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var lines = reader.GetFieldValue<string[]>(3);
            var codes = reader.GetFieldValue<string[]>(4);
            var colours = reader.GetFieldValue<string[]>(5);
            results.Add(new StationSuggestion(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                [.. lines.Select((l, i) => new StationLineSuggestion(l, codes[i], colours[i].Length == 0 ? null : colours[i]))]));
        }

        return results;
    }

    public async Task<IReadOnlyList<StationSuggestion>> ListStationsAsync(string countryCode, DateOnly today, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand("""
            SELECT s.station_id, s.name_en, s.name_my,
              ARRAY(SELECT sl.line_code FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = s.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ARRAY(SELECT sl.station_code FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = s.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code),
              ARRAY(SELECT COALESCE(tl.colour::text, '') FROM search.transit_station_line sl LEFT JOIN search.transit_line tl ON tl.country_code = @c AND tl.code = sl.line_code
                    WHERE sl.station_id = s.station_id ORDER BY tl.sort_order NULLS LAST, sl.line_code)
            FROM search.transit_station s
            WHERE s.country_code = @c AND s.opened_on <= @today AND (s.closed_on IS NULL OR s.closed_on > @today)
            ORDER BY s.name_en, s.station_id
            """);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        command.Parameters.Add(new NpgsqlParameter("today", NpgsqlDbType.Date) { Value = today });
        var results = new List<StationSuggestion>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var lines = reader.GetFieldValue<string[]>(3);
            var codes = reader.GetFieldValue<string[]>(4);
            var colours = reader.GetFieldValue<string[]>(5);
            results.Add(new StationSuggestion(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                [.. lines.Select((l, i) => new StationLineSuggestion(l, codes[i], colours[i].Length == 0 ? null : colours[i].Trim()))]));
        }

        return results;
    }

    public async Task<IReadOnlyList<AreaSummary>> ListAreasAsync(string countryCode, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand("""
            SELECT area_id, type, parent_id, name_en, name_my FROM search.area
            WHERE country_code = @c AND type IN ('region', 'planning_area') ORDER BY name_en, area_id
            """);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        var results = new List<AreaSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new AreaSummary(reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        return results;
    }

    public async Task<IReadOnlyList<TransitLineSummary>> ListLinesAsync(string countryCode, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand("""
            SELECT code, transport_type, colour, name_en, name_my, sort_order FROM search.transit_line
            WHERE country_code = @c ORDER BY sort_order, code
            """);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        var results = new List<TransitLineSummary>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new TransitLineSummary(reader.GetString(0), reader.GetString(1), reader.GetString(2).Trim(), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetInt32(5)));
        }

        return results;
    }
}
