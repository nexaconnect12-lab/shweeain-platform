using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingPhotoIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid[]>(
                name: "photo_ids",
                schema: "search",
                table: "room_listing_index",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            // Search.Api reads this table column by column (see SearchApiRole), so a new column needs its own grant.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search_api') THEN
                    GRANT SELECT (photo_ids) ON search.room_listing_index TO shweeain_search_api;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "photo_ids",
                schema: "search",
                table: "room_listing_index");
        }
    }
}
