using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// K-35 / THREAT_MODEL T-29: Search.Api connects as <c>shweeain_search_api</c>, which may only read the search read
    /// model (SELECT on every <c>search</c> table, now and later, except the migrations history and
    /// the listings' <c>postal_code</c>, which would lead to the exact building point, K-42). Its one write area is
    /// the Saved Search &amp; Alerts data it owns (ADR-0016): saved rooms and saved searches, and removing the unsent
    /// alerts of a saved search the user deletes. Search.Indexer keeps <c>shweeain_search</c> (read-write). The role is
    /// created by <c>infrastructure/database/init/02-search-api-role.sh</c>; without it (other deployments) this is skipped,
    /// and that script grants the same when it runs after the migrations.
    /// </summary>
    public partial class SearchApiRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    GRANT USAGE ON SCHEMA search TO shweeain_search_api;
                    GRANT USAGE ON SCHEMA alert TO shweeain_search_api;
                    GRANT SELECT ON ALL TABLES IN SCHEMA search TO shweeain_search_api;
                    REVOKE ALL ON search.__ef_migrations_history FROM shweeain_search_api;
                    -- Everything in room_listing_index except postal_code: with postal_point it would give the exact building point (K-42).
                    -- Column rights do not extend to columns added later: a migration that adds one must grant it.
                    REVOKE SELECT ON search.room_listing_index FROM shweeain_search_api;
                    EXECUTE (SELECT format('GRANT SELECT (%s) ON search.room_listing_index TO shweeain_search_api', string_agg(quote_ident(attname), ', '))
                             FROM pg_attribute WHERE attrelid = 'search.room_listing_index'::regclass AND attnum > 0 AND NOT attisdropped AND attname <> 'postal_code');
                    ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA search GRANT SELECT ON TABLES TO shweeain_search_api;
                    GRANT SELECT, INSERT, DELETE ON alert.saved_listing TO shweeain_search_api;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON alert.saved_search TO shweeain_search_api;
                    GRANT SELECT, DELETE ON alert.alert_delivery TO shweeain_search_api;
                    GRANT SELECT, DELETE ON alert.outbox TO shweeain_search_api;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA search REVOKE SELECT ON TABLES FROM shweeain_search_api;
                    REVOKE ALL ON ALL TABLES IN SCHEMA search FROM shweeain_search_api;
                    REVOKE ALL ON ALL TABLES IN SCHEMA alert FROM shweeain_search_api;
                    REVOKE USAGE ON SCHEMA search FROM shweeain_search_api;
                    REVOKE USAGE ON SCHEMA alert FROM shweeain_search_api;
                  END IF;
                END $$;
                """);
        }
    }
}
