using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SavedSearchAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "alert");

            migrationBuilder.CreateTable(
                name: "alert_delivery",
                schema: "alert",
                columns: table => new
                {
                    saved_search_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_delivery", x => new { x.saved_search_id, x.listing_id });
                });

            migrationBuilder.CreateTable(
                name: "listing_candidate",
                schema: "alert",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enqueued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_candidate", x => x.listing_id);
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "alert",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    event_version = table.Column<int>(type: "integer", nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_outbox", x => x.id);
                    table.CheckConstraint("ck_alert_outbox_priority", "priority IN ('normal', 'visibility')");
                });

            migrationBuilder.CreateTable(
                name: "saved_listing",
                schema: "alert",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    unavailable_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saved_listing", x => new { x.user_id, x.listing_id });
                });

            migrationBuilder.CreateTable(
                name: "saved_search",
                schema: "alert",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    filter = table.Column<string>(type: "jsonb", nullable: false),
                    country_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    price_max = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    postal_latitude = table.Column<double>(type: "double precision", nullable: true),
                    postal_longitude = table.Column<double>(type: "double precision", nullable: true),
                    frequency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    alerts_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saved_search", x => x.id);
                    table.CheckConstraint("ck_saved_search_frequency", "frequency IN ('instant', 'daily')");
                    table.CheckConstraint("ck_saved_search_name", "char_length(name) BETWEEN 1 AND 200");
                });

            migrationBuilder.CreateTable(
                name: "wanted_alert",
                schema: "alert",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wanted_alert", x => new { x.request_id, x.advertiser_id });
                });

            migrationBuilder.CreateTable(
                name: "wanted_candidate",
                schema: "alert",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enqueued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wanted_candidate", x => x.request_id);
                });

            migrationBuilder.CreateTable(
                name: "wanted_request",
                schema: "search",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    country_code = table.Column<string>(type: "character(2)", fixedLength: true, maxLength: 2, nullable: false),
                    filter = table.Column<string>(type: "jsonb", nullable: true),
                    price_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    price_max = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wanted_request", x => x.request_id);
                    table.CheckConstraint("ck_wanted_request_active", "NOT active OR (filter IS NOT NULL AND published_at IS NOT NULL AND expires_at IS NOT NULL)");
                    table.CheckConstraint("ck_wanted_request_version", "last_version >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_alert_delivery_user",
                schema: "alert",
                table: "alert_delivery",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_listing_candidate_enqueued",
                schema: "alert",
                table: "listing_candidate",
                column: "enqueued_at");

            migrationBuilder.CreateIndex(
                name: "ix_alert_outbox_unpublished",
                schema: "alert",
                table: "outbox",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_saved_listing_listing",
                schema: "alert",
                table: "saved_listing",
                column: "listing_id");

            migrationBuilder.CreateIndex(
                name: "ix_saved_listing_user_saved",
                schema: "alert",
                table: "saved_listing",
                columns: new[] { "user_id", "saved_at", "listing_id" });

            migrationBuilder.CreateIndex(
                name: "ix_saved_search_alerts",
                schema: "alert",
                table: "saved_search",
                columns: new[] { "country_code", "id" },
                filter: "alerts_enabled");

            migrationBuilder.CreateIndex(
                name: "ix_saved_search_user",
                schema: "alert",
                table: "saved_search",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_alert_advertiser",
                schema: "alert",
                table: "wanted_alert",
                column: "advertiser_id");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_candidate_enqueued",
                schema: "alert",
                table: "wanted_candidate",
                column: "enqueued_at");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_request_active",
                schema: "search",
                table: "wanted_request",
                columns: new[] { "country_code", "published_at" },
                filter: "active");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_request_owner",
                schema: "search",
                table: "wanted_request",
                column: "owner_id");

            // The Search service hosts the Saved Search & Alerts context (ADR-0016): its runtime role reads and writes the
            // alert schema (rows only; no TRUNCATE, no DDL). The init script created the schema but granted it to no one.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search') THEN
                    GRANT USAGE ON SCHEMA alert TO shweeain_search;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA alert TO shweeain_search;
                    ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA alert GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_search;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_delivery",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "listing_candidate",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "saved_listing",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "saved_search",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "wanted_alert",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "wanted_candidate",
                schema: "alert");

            migrationBuilder.DropTable(
                name: "wanted_request",
                schema: "search");
        }
    }
}
