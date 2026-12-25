using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingRestored : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history");

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history",
                sql: "action IN ('submitted', 'approved', 'rejected', 'edited', 'held_for_review', 'resubmitted', 'paused', 'resumed', 'marked_rented', 'expired', 'reposted', 'availability_confirmed', 'archived', 'removed', 'deleted', 'restored')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history");

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history",
                sql: "action IN ('submitted', 'approved', 'rejected', 'edited', 'held_for_review', 'resubmitted', 'paused', 'resumed', 'marked_rented', 'expired', 'reposted', 'availability_confirmed', 'archived', 'removed', 'deleted')");
        }
    }
}
