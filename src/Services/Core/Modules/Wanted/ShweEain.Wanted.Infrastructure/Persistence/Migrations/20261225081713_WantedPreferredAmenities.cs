using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Wanted.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WantedPreferredAmenities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_wanted_ad_sets",
                schema: "wanted",
                table: "wanted_ad");

            migrationBuilder.AddColumn<int[]>(
                name: "preferred_amenity_ids",
                schema: "wanted",
                table: "wanted_ad",
                type: "integer[]",
                nullable: false,
                defaultValue: new int[0]);

            migrationBuilder.AddCheckConstraint(
                name: "ck_wanted_ad_sets",
                schema: "wanted",
                table: "wanted_ad",
                sql: "cardinality(station_ids) <= 20 AND cardinality(line_codes) <= 10 AND cardinality(about_me) <= 10 AND cardinality(looking_for) <= 10 AND cardinality(preferred_amenity_ids) <= 20");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_wanted_ad_sets",
                schema: "wanted",
                table: "wanted_ad");

            migrationBuilder.DropColumn(
                name: "preferred_amenity_ids",
                schema: "wanted",
                table: "wanted_ad");

            migrationBuilder.AddCheckConstraint(
                name: "ck_wanted_ad_sets",
                schema: "wanted",
                table: "wanted_ad",
                sql: "cardinality(station_ids) <= 20 AND cardinality(line_codes) <= 10 AND cardinality(about_me) <= 10 AND cardinality(looking_for) <= 10");
        }
    }
}
