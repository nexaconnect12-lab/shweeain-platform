using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfferGender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "for_gender",
                schema: "search",
                table: "room_listing_index",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rli_for_gender",
                schema: "search",
                table: "room_listing_index",
                sql: "for_gender IN ('unknown', 'male', 'female', 'both')");

            // Search.Api reads this table column by column (see SearchApiRole), so a new column needs its own grant.
            // Ads indexed before this say "unknown" until rebuild-search-index has run.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    GRANT SELECT (for_gender) ON search.room_listing_index TO shweeain_search_api;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rli_for_gender",
                schema: "search",
                table: "room_listing_index");

            migrationBuilder.DropColumn(
                name: "for_gender",
                schema: "search",
                table: "room_listing_index");
        }
    }
}
