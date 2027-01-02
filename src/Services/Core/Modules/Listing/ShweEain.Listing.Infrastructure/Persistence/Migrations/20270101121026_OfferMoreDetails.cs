using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfferMoreDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "aircon",
                schema: "listing",
                table: "rental_offer",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddColumn<string>(
                name: "couples",
                schema: "listing",
                table: "rental_offer",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddColumn<string>(
                name: "floor_level",
                schema: "listing",
                table: "rental_offer",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rental_offer_aircon",
                schema: "listing",
                table: "rental_offer",
                sql: "aircon IN ('unknown', 'any_time', 'limited_hours')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rental_offer_couples",
                schema: "listing",
                table: "rental_offer",
                sql: "couples IN ('unknown', 'yes', 'no')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rental_offer_floor_level",
                schema: "listing",
                table: "rental_offer",
                sql: "floor_level IN ('unknown', 'low', 'middle', 'high')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rental_offer_aircon",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rental_offer_couples",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropCheckConstraint(
                name: "ck_rental_offer_floor_level",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropColumn(
                name: "aircon",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropColumn(
                name: "couples",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropColumn(
                name: "floor_level",
                schema: "listing",
                table: "rental_offer");
        }
    }
}
