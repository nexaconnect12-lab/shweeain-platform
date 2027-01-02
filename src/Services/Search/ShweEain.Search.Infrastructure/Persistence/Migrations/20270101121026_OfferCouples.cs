using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfferCouples : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "couples",
                schema: "search",
                table: "room_listing_index",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rli_couples",
                schema: "search",
                table: "room_listing_index",
                sql: "couples IN ('unknown', 'yes', 'no')");

            // As for for_gender: Search.Api reads this table column by column, so a new column needs its own grant.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    GRANT SELECT (couples) ON search.room_listing_index TO shweeain_search_api;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rli_couples",
                schema: "search",
                table: "room_listing_index");

            migrationBuilder.DropColumn(
                name: "couples",
                schema: "search",
                table: "room_listing_index");
        }
    }
}
