using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AvailabilityCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "availability_asked_at",
                schema: "listing",
                table: "listing",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history",
                sql: "action IN ('submitted', 'approved', 'rejected', 'edited', 'held_for_review', 'resubmitted', 'paused', 'resumed', 'marked_rented', 'expired', 'reposted', 'availability_confirmed', 'archived', 'removed', 'deleted', 'restored', 'paused_without_answer')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history");

            migrationBuilder.DropColumn(
                name: "availability_asked_at",
                schema: "listing",
                table: "listing");

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_history_action",
                schema: "listing",
                table: "listing_history",
                sql: "action IN ('submitted', 'approved', 'rejected', 'edited', 'held_for_review', 'resubmitted', 'paused', 'resumed', 'marked_rented', 'expired', 'reposted', 'availability_confirmed', 'archived', 'removed', 'deleted', 'restored')");
        }
    }
}
