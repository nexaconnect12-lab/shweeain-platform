using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ShweEain.Search.Application;

namespace ShweEain.Core.IntegrationTests;

/// <summary>
/// K-35 / THREAT_MODEL T-29: Search.Api's role <c>shweeain_search_api</c> (created by
/// <c>infrastructure/database/init/02-search-api-role.sh</c>, granted by the <c>SearchApiRole</c> migration) reads the
/// read model but cannot change it; its only writes are the saved rooms and saved searches it owns (ADR-0016) and the
/// anonymous search counts (ADR-0024).
/// The full HTTP flows as this role: <c>SearchApiTests</c>, <c>SavedApiTests</c>, <c>ProfileSearchTests</c>.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SearchApiRoleTests(DatabaseFixture db)
{
    private const string Role = "shweeain_search_api";

    [Theory]
    [InlineData("INSERT INTO search.room_listing_index (listing_id) VALUES (gen_random_uuid())")]
    [InlineData("UPDATE search.room_listing_index SET price_amount = 1")]
    [InlineData("DELETE FROM search.room_listing_index")]
    [InlineData("DELETE FROM search.listing_station_distance")]
    [InlineData("UPDATE search.index_setting SET value = '5000' WHERE name = 'station_distance_meters'")]
    [InlineData("INSERT INTO search.index_setting (name, value, updated_at) VALUES ('x', 'y', now())")]
    [InlineData("INSERT INTO search.user_block_state (user_id, last_version, deleted, updated_at) VALUES (gen_random_uuid(), 0, TRUE, now())")]
    [InlineData("DELETE FROM search.user_block")]
    [InlineData("UPDATE search.advertiser SET contact_verified = TRUE")]
    [InlineData("UPDATE search.transit_station SET name_en = 'x'")]
    [InlineData("DELETE FROM search.index_state")]
    [InlineData("UPDATE search.wanted_request SET active = FALSE")]
    [InlineData("TRUNCATE search.room_listing_index")]
    [InlineData("SELECT count(*) FROM search.__ef_migrations_history")]
    [InlineData("SELECT 1 FROM search.user_block_state FOR UPDATE")]
    [InlineData("SELECT postal_code FROM search.room_listing_index")]
    [InlineData("SELECT * FROM search.room_listing_index")]
    [InlineData("INSERT INTO alert.listing_candidate (listing_id, enqueued_at) VALUES (gen_random_uuid(), now())")]
    [InlineData("UPDATE alert.saved_listing SET saved_at = now()")]
    [InlineData("INSERT INTO alert.alert_delivery SELECT * FROM alert.alert_delivery LIMIT 0")]
    [InlineData("SELECT count(*) FROM alert.wanted_alert")]
    [InlineData("SELECT count(*) FROM listing.listing")]
    [InlineData("CREATE TABLE search.x (id int)")]
    public async Task Search_api_role_cannot_write_the_read_model_or_read_postal_codes_of_listings(string sql)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(Role, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState); // 42501
    }

    [Fact]
    public async Task Search_api_role_reads_every_read_model_table()
    {
        foreach (var table in new[] { "room_listing_index", "listing_station_distance", "transit_station", "transit_station_line", "transit_line", "area", "postal_point", "index_setting", "user_block", "user_block_state", "advertiser", "wanted_request", "search_daily_stat" })
        {
            Assert.True(await db.ScalarAsync<long>(Role, $"SELECT count(*) FROM search.{table}") >= 0);
        }
    }

    [Fact]
    public async Task Search_api_role_serves_searches()
    {
        // Index as the indexer role, search as Search.Api's role.
        const string C = "XL";
        Guid[] photos = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        using (var indexer = db.CreateSearchHost())
        {
            await SearchReadModelTests.IndexAsync(indexer, ListingIndexProjection.Build(SearchReadModelTests.Snapshot(C, "Read only") with { PhotoIds = photos }));
        }

        using var api = db.CreateSearchHost(settings: new Dictionary<string, string?>
        {
            ["Postgres:Username"] = Role,
            ["Postgres:Password"] = db.PasswordOf(Role),
        });
        var result = await SearchReadModelTests.SearchAsync(api, new SearchFilter { Country = C });
        Assert.Equal(SearchOutcome.Ok, result.Outcome);
        var item = Assert.Single(result.Page!.Items);
        Assert.Equal(photos[0], item.CoverPhotoId);
        Assert.Equal(photos, item.PhotoIds); // in display order
        await using var scope = api.Services.CreateAsyncScope();
        Assert.Equal(1, (await scope.ServiceProvider.GetRequiredService<SearchService>().CountAsync(new SearchFilter { Country = C }, default)).Count);
    }
}
