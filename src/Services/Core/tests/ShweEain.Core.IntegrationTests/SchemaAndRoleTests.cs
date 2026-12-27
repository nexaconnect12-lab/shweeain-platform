using Npgsql;

namespace ShweEain.Core.IntegrationTests;

/// <summary>Migrations run as the owner role; runtime roles get data access only (DATABASE_DESIGN.md §1, Roles).</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class SchemaAndRoleTests(DatabaseFixture db)
{
    [Fact]
    public async Task Every_location_table_is_owned_by_the_owner_role()
    {
        var owners = await db.ScalarAsync<string[]>("admin",
            "SELECT array_agg(DISTINCT tableowner::text) FROM pg_tables WHERE schemaname = 'location'");
        var tables = await db.ScalarAsync<long>("admin", "SELECT count(*) FROM pg_tables WHERE schemaname = 'location'");

        Assert.Equal(["shweeain_owner"], owners);
        Assert.Equal(10, tables); // 9 tables (outbox from Phase 08, address_lookup_day from Phase 22) + EF migrations history
    }

    [Fact]
    public async Task Core_role_can_read_location_data()
    {
        Assert.Equal(20L, await db.ScalarAsync<long>("shweeain_core", "SELECT count(*) FROM location.transit_station WHERE key LIKE 'SYN-%'"));
    }

    [Fact]
    public async Task Core_role_cannot_change_the_schema()
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ScalarAsync<object>("shweeain_core", "CREATE TABLE location.should_fail (id int)"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);

        ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ScalarAsync<object>("shweeain_core", "ALTER TABLE location.transit_station ADD COLUMN x int"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Theory]
    [InlineData("DELETE FROM location.import_run")]
    [InlineData("DELETE FROM location.__ef_migrations_history")]
    [InlineData("UPDATE location.country SET is_active = is_active")]
    [InlineData("UPDATE location.transit_station SET country_code = country_code")]
    [InlineData("INSERT INTO location.country (code) SELECT code FROM location.country WHERE false")]
    [InlineData("TRUNCATE location.postal_lookup")]
    public async Task Core_role_cannot_change_other_location_data(string sql)
    {
        // The portal edits single records (ADR-0022); imports and migrations run as the owner (security review M1).
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ScalarAsync<object>("shweeain_core", sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Search_role_cannot_read_the_location_schema()
    {
        // Search gets station data through its own read model (search.transit_station, Phase 07), never by joining here.
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ScalarAsync<long>("shweeain_search", "SELECT count(*) FROM location.transit_station WHERE key LIKE 'SYN-%'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    public async Task Migrating_again_is_a_no_op()
    {
        await using var context = db.CreateOwnerContext();
        await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.MigrateAsync(context.Database);
        Assert.Empty(await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetPendingMigrationsAsync(context.Database));
    }
}
