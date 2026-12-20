using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_publication_kind",
                schema: "listing",
                table: "listing_publication");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "listing",
                table: "listing",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "expiry_reminder_at",
                schema: "listing",
                table: "listing",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "listing_daily_stat",
                schema: "listing",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    views = table.Column<int>(type: "integer", nullable: false),
                    shares = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_daily_stat", x => new { x.listing_id, x.day });
                    table.CheckConstraint("ck_listing_daily_stat_counts", "views >= 0 AND shares >= 0");
                });

            migrationBuilder.CreateTable(
                name: "listing_history",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    action = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    state_after = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    changes = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    price_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    seq = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_history", x => x.id);
                    table.CheckConstraint("ck_listing_history_action", "action IN ('submitted', 'approved', 'rejected', 'edited', 'held_for_review', 'resubmitted', 'paused', 'resumed', 'marked_rented', 'expired', 'reposted', 'availability_confirmed', 'archived', 'removed', 'deleted')");
                    table.CheckConstraint("ck_listing_history_changes", "cardinality(changes) <= 10");
                    table.CheckConstraint("ck_listing_history_state_after", "state_after IN ('draft', 'pending_review', 'active', 'paused', 'rented', 'expired', 'archived', 'rejected', 'removed')");
                    table.ForeignKey(
                        name: "fk_listing_history_listing",
                        column: x => x.listing_id,
                        principalSchema: "listing",
                        principalTable: "listing",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_publication_kind",
                schema: "listing",
                table: "listing_publication",
                sql: "kind IN ('published', 'resumed', 'reposted', 'reinstated')");

            migrationBuilder.CreateIndex(
                name: "ix_listing_daily_stat_day",
                schema: "listing",
                table: "listing_daily_stat",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "ix_listing_history_listing_id_at",
                schema: "listing",
                table: "listing_history",
                columns: new[] { "listing_id", "at" });

            // The history is append-only for the Core runtime role, like the publication and repost history; the
            // statistics rows are upserted and purged, so only TRUNCATE is taken away.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE UPDATE, DELETE, TRUNCATE ON listing.listing_history FROM shweeain_core;
                    REVOKE TRUNCATE ON listing.listing_daily_stat FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_daily_stat",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "listing_history",
                schema: "listing");

            migrationBuilder.DropCheckConstraint(
                name: "ck_listing_publication_kind",
                schema: "listing",
                table: "listing_publication");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "listing",
                table: "listing");

            migrationBuilder.DropColumn(
                name: "expiry_reminder_at",
                schema: "listing",
                table: "listing");

            migrationBuilder.AddCheckConstraint(
                name: "ck_listing_publication_kind",
                schema: "listing",
                table: "listing_publication",
                sql: "kind IN ('published', 'resumed', 'reposted')");
        }
    }
}
