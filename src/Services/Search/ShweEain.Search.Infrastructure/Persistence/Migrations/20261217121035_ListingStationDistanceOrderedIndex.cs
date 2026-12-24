using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingStationDistanceOrderedIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_listing_station_distance_listing_id",
                schema: "search",
                table: "listing_station_distance");

            migrationBuilder.CreateIndex(
                name: "ix_listing_station_distance_listing",
                schema: "search",
                table: "listing_station_distance",
                columns: new[] { "listing_id", "distance_m", "station_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_listing_station_distance_listing",
                schema: "search",
                table: "listing_station_distance");

            migrationBuilder.CreateIndex(
                name: "ix_listing_station_distance_listing_id",
                schema: "search",
                table: "listing_station_distance",
                column: "listing_id");
        }
    }
}
