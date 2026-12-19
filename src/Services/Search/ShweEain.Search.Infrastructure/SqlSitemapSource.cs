using Npgsql;
using NpgsqlTypes;
using ShweEain.Search.Application;

namespace ShweEain.Search.Infrastructure;

/// <summary>Searchable listings for the sitemap: the same visibility rule as search (country, not expired).</summary>
internal sealed class SqlSitemapSource(SearchDataSource dataSource) : ISitemapSource
{
    public async Task<long> CountAsync(string countryCode, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand(
            "SELECT count(*) FROM search.room_listing_index r WHERE r.country_code = @c AND r.expires_at > @asOf");
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        command.Parameters.Add(new NpgsqlParameter("asOf", NpgsqlDbType.TimestampTz) { Value = asOf });
        return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<IReadOnlyList<SitemapEntry>> ListAsync(string countryCode, DateTimeOffset asOf, int offset, int limit, CancellationToken cancellationToken)
    {
        await using var command = dataSource.Value.CreateCommand("""
            SELECT r.listing_id, r.updated_at FROM search.room_listing_index r
            WHERE r.country_code = @c AND r.expires_at > @asOf
            ORDER BY r.listing_id
            OFFSET @offset LIMIT @limit
            """);
        command.Parameters.Add(new NpgsqlParameter("c", NpgsqlDbType.Char) { Value = countryCode });
        command.Parameters.Add(new NpgsqlParameter("asOf", NpgsqlDbType.TimestampTz) { Value = asOf });
        command.Parameters.Add(new NpgsqlParameter("offset", NpgsqlDbType.Integer) { Value = offset });
        command.Parameters.Add(new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = limit });
        var results = new List<SitemapEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            results.Add(new SitemapEntry(reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1)));
        }

        return results;
    }
}