using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using NpgsqlTypes;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "search");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "index_state",
                schema: "search",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false),
                    deleted = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_index_state", x => x.listing_id);
                });

            migrationBuilder.CreateTable(
                name: "room_listing_index",
                schema: "search",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    location = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    postal_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    area_id = table.Column<int>(type: "integer", nullable: true),
                    property_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    flat_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    room_types = table.Column<string[]>(type: "text[]", nullable: false),
                    arrangement = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bathroom_types = table.Column<string[]>(type: "text[]", nullable: false),
                    furnishings = table.Column<string[]>(type: "text[]", nullable: false),
                    bed_types = table.Column<string[]>(type: "text[]", nullable: false),
                    price_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    price_basis = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    price_period = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    deposit_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    deposit_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    deposit_amount_derived = table.Column<bool>(type: "boolean", nullable: false),
                    agent_fee_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    agent_fee_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    utilities_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    est_monthly_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    est_move_in_total = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    cost_estimate_complete = table.Column<bool>(type: "boolean", nullable: false),
                    max_occupancy = table.Column<short>(type: "smallint", nullable: true),
                    current_occupants = table.Column<short>(type: "smallint", nullable: true),
                    available_spaces = table.Column<short>(type: "smallint", nullable: true),
                    cooking_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    smoking_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    visitor_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    pet_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    owner_staying = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    available_from = table.Column<DateOnly>(type: "date", nullable: false),
                    min_lease_months = table.Column<short>(type: "smallint", nullable: true),
                    max_lease_months = table.Column<short>(type: "smallint", nullable: true),
                    amenity_ids = table.Column<int[]>(type: "integer[]", nullable: false),
                    advertiser_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    contact_verified = table.Column<bool>(type: "boolean", nullable: false),
                    identity_verified = table.Column<bool>(type: "boolean", nullable: false),
                    photo_count = table.Column<short>(type: "smallint", nullable: false),
                    completeness_score = table.Column<double>(type: "double precision", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    listed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    availability_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reposted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    title_my = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    title_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    search_text_en = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "to_tsvector('english'::regconfig, coalesce(title_en, ''))", stored: true),
                    search_text_trgm = table.Column<string>(type: "text", nullable: true, computedColumnSql: "lower(coalesce(title_my, '') || ' ' || coalesce(title_en, ''))", stored: true),
                    indexed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room_listing_index", x => x.listing_id);
                    table.CheckConstraint("ck_rli_agent_fee_status", "agent_fee_status IN ('unknown', 'required', 'none')");
                    table.CheckConstraint("ck_rli_cooking_policy", "cooking_policy IN ('unknown', 'full', 'light', 'none')");
                    table.CheckConstraint("ck_rli_deposit_status", "deposit_status IN ('unknown', 'required', 'none')");
                    table.CheckConstraint("ck_rli_estimate", "cost_estimate_complete = (est_move_in_total IS NOT NULL)");
                    table.CheckConstraint("ck_rli_house_rules", "smoking_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed') AND visitor_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed') AND pet_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed')");
                    table.CheckConstraint("ck_rli_owner_staying", "owner_staying IN ('unknown', 'yes', 'no')");
                    table.CheckConstraint("ck_rli_price_basis", "price_basis IN ('per_person', 'per_bed', 'per_room', 'per_property')");
                    table.CheckConstraint("ck_rli_utilities_status", "utilities_status IN ('unknown', 'included', 'separate')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_rli_amenities",
                schema: "search",
                table: "room_listing_index",
                column: "amenity_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_rli_available",
                schema: "search",
                table: "room_listing_index",
                column: "available_from");

            migrationBuilder.CreateIndex(
                name: "ix_rli_expires",
                schema: "search",
                table: "room_listing_index",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_rli_fts",
                schema: "search",
                table: "room_listing_index",
                column: "search_text_en")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_rli_listed",
                schema: "search",
                table: "room_listing_index",
                columns: new[] { "country_code", "listed_at", "listing_id" },
                descending: new[] { false, true, false });

            migrationBuilder.CreateIndex(
                name: "ix_rli_location",
                schema: "search",
                table: "room_listing_index",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_rli_price",
                schema: "search",
                table: "room_listing_index",
                columns: new[] { "country_code", "price_basis", "price_amount", "listing_id" });

            migrationBuilder.CreateIndex(
                name: "ix_rli_room_types",
                schema: "search",
                table: "room_listing_index",
                column: "room_types")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_rli_trgm",
                schema: "search",
                table: "room_listing_index",
                column: "search_text_trgm")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            // The runtime role (Search.Api and Search.Indexer) keeps data access to the read model but must not alter the
            // migration history or truncate tables (as for the listing and location schemas).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_search') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON search.__ef_migrations_history FROM shweeain_search;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA search FROM shweeain_search;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "index_state",
                schema: "search");

            migrationBuilder.DropTable(
                name: "room_listing_index",
                schema: "search");
        }
    }
}
