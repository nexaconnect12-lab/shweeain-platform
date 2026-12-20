using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Wanted.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialWanted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "wanted");

            migrationBuilder.CreateTable(
                name: "wanted_ad",
                schema: "wanted",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    linked_listing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description_my = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    description_en = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reposted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    repost_count = table.Column<int>(type: "integer", nullable: false),
                    found_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    fresh_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    about_me = table.Column<string[]>(type: "text[]", nullable: false),
                    arrangements = table.Column<string[]>(type: "text[]", nullable: false),
                    budget_basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    budget_currency = table.Column<string>(type: "char(3)", nullable: true),
                    budget_max = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    contact_channels = table.Column<string[]>(type: "text[]", nullable: false),
                    cooking = table.Column<string[]>(type: "text[]", nullable: false),
                    flexible_days = table.Column<int>(type: "integer", nullable: true),
                    group_size = table.Column<int>(type: "integer", nullable: true),
                    lease_months = table.Column<int>(type: "integer", nullable: true),
                    line_codes = table.Column<string[]>(type: "text[]", nullable: false),
                    looking_for = table.Column<string[]>(type: "text[]", nullable: false),
                    max_deposit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    max_distance_m = table.Column<int>(type: "integer", nullable: true),
                    max_sharing = table.Column<int>(type: "integer", nullable: true),
                    move_in = table.Column<DateOnly>(type: "date", nullable: true),
                    property_types = table.Column<string[]>(type: "text[]", nullable: false),
                    review_flags = table.Column<string[]>(type: "text[]", nullable: false),
                    room_types = table.Column<string[]>(type: "text[]", nullable: false),
                    station_ids = table.Column<int[]>(type: "integer[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_wanted_ad", x => x.id);
                    table.CheckConstraint("ck_wanted_ad_budget", "budget_max IS NULL OR (budget_max > 0 AND budget_currency IS NOT NULL AND budget_basis IS NOT NULL AND move_in IS NOT NULL)");
                    table.CheckConstraint("ck_wanted_ad_budget_basis", "budget_basis IS NULL OR budget_basis IN ('per_person', 'per_bed', 'per_room', 'per_property')");
                    table.CheckConstraint("ck_wanted_ad_description", "description_my IS NOT NULL OR description_en IS NOT NULL");
                    table.CheckConstraint("ck_wanted_ad_group_size", "group_size IS NULL OR group_size BETWEEN 1 AND 8");
                    table.CheckConstraint("ck_wanted_ad_kind", "kind IN ('room_wanted', 'roommate_wanted', 'existing_tenant_seeking', 'group_seeking')");
                    table.CheckConstraint("ck_wanted_ad_kind_content", "(kind = 'existing_tenant_seeking') = (linked_listing_id IS NOT NULL) AND (kind = 'existing_tenant_seeking') = (budget_max IS NULL)");
                    table.CheckConstraint("ck_wanted_ad_sets", "cardinality(station_ids) <= 20 AND cardinality(line_codes) <= 10 AND cardinality(about_me) <= 10 AND cardinality(looking_for) <= 10");
                    table.CheckConstraint("ck_wanted_ad_state", "state IN ('pending_review', 'active', 'paused', 'found', 'expired', 'archived', 'rejected')");
                    table.CheckConstraint("ck_wanted_ad_version", "version >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_wanted_ad_expiry",
                schema: "wanted",
                table: "wanted_ad",
                column: "expires_at",
                filter: "state = 'active'");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_ad_live",
                schema: "wanted",
                table: "wanted_ad",
                columns: new[] { "country_code", "fresh_at", "id" },
                descending: new[] { false, true, true },
                filter: "state = 'active' AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_ad_owner_id",
                schema: "wanted",
                table: "wanted_ad",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_ad_review",
                schema: "wanted",
                table: "wanted_ad",
                column: "updated_at",
                filter: "state = 'pending_review' AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wanted_ad_station_ids",
                schema: "wanted",
                table: "wanted_ad",
                column: "station_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            // The Core runtime role reads and writes wanted rows (default privileges from 01-init.sh) but must not touch the
            // migrations history or truncate tables.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON wanted.__ef_migrations_history FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA wanted FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wanted_ad",
                schema: "wanted");
        }
    }
}
