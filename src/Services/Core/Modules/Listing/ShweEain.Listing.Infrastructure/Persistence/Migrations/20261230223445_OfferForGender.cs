using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfferForGender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "for_gender",
                schema: "listing",
                table: "rental_offer",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "unknown");

            migrationBuilder.AddCheckConstraint(
                name: "ck_rental_offer_for_gender",
                schema: "listing",
                table: "rental_offer",
                sql: "for_gender IN ('unknown', 'male', 'female', 'both')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_rental_offer_for_gender",
                schema: "listing",
                table: "rental_offer");

            migrationBuilder.DropColumn(
                name: "for_gender",
                schema: "listing",
                table: "rental_offer");
        }
    }
}
