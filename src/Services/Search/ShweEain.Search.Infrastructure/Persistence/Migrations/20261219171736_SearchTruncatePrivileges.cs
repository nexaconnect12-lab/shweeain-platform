using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SearchTruncatePrivileges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tables added after InitialSearch (user blocks in Phase 11, advertisers in Phase 12) got TRUNCATE from the
            // default privileges again; the runtime role never needs it (Phase 12 review L9).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search') THEN
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA search FROM shweeain_search;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
