using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialListing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "listing");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "listing",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    offer_key = table.Column<string>(type: "char(64)", nullable: false),
                    state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    contact_channels = table.Column<string[]>(type: "text[]", nullable: false),
                    review_flags = table.Column<string[]>(type: "text[]", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    reposted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    repost_count = table.Column<int>(type: "integer", nullable: false),
                    availability_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    removal_reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    title_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    title_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    description_my = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    description_en = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing", x => x.id);
                    table.CheckConstraint("ck_listing_active_dates", "state NOT IN ('active', 'paused') OR (published_at IS NOT NULL AND expires_at IS NOT NULL)");
                    table.CheckConstraint("ck_listing_country", "country_code ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_listing_offer_key", "offer_key ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_listing_repost_count", "repost_count >= 0");
                    table.CheckConstraint("ck_listing_state", "state IN ('draft', 'pending_review', 'active', 'paused', 'rented', 'expired', 'archived', 'rejected', 'removed')");
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "listing",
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
                    attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => x.id);
                    table.CheckConstraint("ck_outbox_priority", "priority IN ('normal', 'visibility')");
                });

            migrationBuilder.CreateTable(
                name: "property",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    property_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    flat_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    public_point = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    owner_staying = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    floor_area_sqm = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    other_occupants = table.Column<int>(type: "integer", nullable: true),
                    block = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    building = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    postal_code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    street = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    version = table.Column<long>(type: "bigint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_property", x => x.id);
                    table.CheckConstraint("ck_property_country", "country_code ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_property_flat_type", "flat_type IN ('unknown', 'one_room', 'two_room', 'three_room', 'four_room', 'five_room', 'executive', 'jumbo', 'not_applicable')");
                    table.CheckConstraint("ck_property_flat_type_hdb", "(property_type = 'hdb') = (flat_type <> 'not_applicable')");
                    table.CheckConstraint("ck_property_floor_area", "floor_area_sqm IS NULL OR floor_area_sqm > 0");
                    table.CheckConstraint("ck_property_other_occupants", "other_occupants IS NULL OR other_occupants BETWEEN 0 AND 50");
                    table.CheckConstraint("ck_property_owner_staying", "owner_staying IN ('unknown', 'yes', 'no')");
                    table.CheckConstraint("ck_property_property_type", "property_type IN ('hdb', 'condo', 'apartment', 'landed', 'shophouse', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "listing_publication",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_publication", x => x.id);
                    table.CheckConstraint("ck_listing_publication_kind", "kind IN ('published', 'resumed', 'reposted')");
                    table.ForeignKey(
                        name: "fk_listing_publication_listing",
                        column: x => x.listing_id,
                        principalSchema: "listing",
                        principalTable: "listing",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "listing_repost",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reposted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    from_state = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    price_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    price_basis = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    available_from = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_repost", x => x.id);
                    table.CheckConstraint("ck_listing_repost_from_state", "from_state IN ('draft', 'pending_review', 'active', 'paused', 'rented', 'expired', 'archived', 'rejected', 'removed')");
                    table.CheckConstraint("ck_listing_repost_price_basis", "price_basis IN ('per_person', 'per_bed', 'per_room', 'per_property')");
                    table.ForeignKey(
                        name: "fk_listing_repost_listing",
                        column: x => x.listing_id,
                        principalSchema: "listing",
                        principalTable: "listing",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rental_offer",
                schema: "listing",
                columns: table => new
                {
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arrangement = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    room_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    amenity_ids = table.Column<int[]>(type: "integer[]", nullable: false),
                    price_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "char(3)", nullable: false),
                    price_basis = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    price_period = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    deposit_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    deposit_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    deposit_months = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: true),
                    agent_fee_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    agent_fee_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    utilities_status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    utilities_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    max_occupancy = table.Column<int>(type: "integer", nullable: true),
                    current_occupants = table.Column<int>(type: "integer", nullable: true),
                    available_from = table.Column<DateOnly>(type: "date", nullable: false),
                    min_lease_months = table.Column<int>(type: "integer", nullable: true),
                    max_lease_months = table.Column<int>(type: "integer", nullable: true),
                    cooking_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    smoking_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    visitor_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    pet_policy = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rental_offer", x => x.listing_id);
                    table.CheckConstraint("ck_rental_offer_agent_fee", "(agent_fee_status = 'required') = (agent_fee_amount IS NOT NULL)");
                    table.CheckConstraint("ck_rental_offer_agent_fee_status", "agent_fee_status IN ('unknown', 'required', 'none')");
                    table.CheckConstraint("ck_rental_offer_arrangement", "arrangement IN ('whole_room', 'shared_room', 'bed_space', 'entire_property')");
                    table.CheckConstraint("ck_rental_offer_basis_arrangement", "(price_basis <> 'per_bed' OR arrangement = 'bed_space') AND (price_basis <> 'per_property' OR arrangement = 'entire_property')");
                    table.CheckConstraint("ck_rental_offer_cooking", "cooking_policy IN ('unknown', 'full', 'light', 'none')");
                    table.CheckConstraint("ck_rental_offer_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_rental_offer_deposit", "(deposit_status = 'required') = (deposit_amount IS NOT NULL OR deposit_months IS NOT NULL)");
                    table.CheckConstraint("ck_rental_offer_deposit_status", "deposit_status IN ('unknown', 'required', 'none')");
                    table.CheckConstraint("ck_rental_offer_lease", "(min_lease_months IS NULL OR min_lease_months >= 1) AND (max_lease_months IS NULL OR max_lease_months >= 1) AND (min_lease_months IS NULL OR max_lease_months IS NULL OR min_lease_months <= max_lease_months)");
                    table.CheckConstraint("ck_rental_offer_occupancy", "(max_occupancy IS NULL OR max_occupancy >= 1) AND (current_occupants IS NULL OR current_occupants >= 0) AND (max_occupancy IS NULL OR current_occupants IS NULL OR current_occupants <= max_occupancy)");
                    table.CheckConstraint("ck_rental_offer_pets", "pet_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed')");
                    table.CheckConstraint("ck_rental_offer_price", "price_amount > 0");
                    table.CheckConstraint("ck_rental_offer_price_basis", "price_basis IN ('per_person', 'per_bed', 'per_room', 'per_property')");
                    table.CheckConstraint("ck_rental_offer_price_period", "price_period IN ('monthly')");
                    table.CheckConstraint("ck_rental_offer_rooms", "cardinality(room_ids) >= 1");
                    table.CheckConstraint("ck_rental_offer_smoking", "smoking_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed')");
                    table.CheckConstraint("ck_rental_offer_utilities", "utilities_status = 'separate' OR utilities_amount IS NULL");
                    table.CheckConstraint("ck_rental_offer_utilities_status", "utilities_status IN ('unknown', 'included', 'separate')");
                    table.CheckConstraint("ck_rental_offer_visitors", "visitor_policy IN ('unknown', 'allowed', 'restricted', 'not_allowed')");
                    table.ForeignKey(
                        name: "fk_rental_offer_listing",
                        column: x => x.listing_id,
                        principalSchema: "listing",
                        principalTable: "listing",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "room",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    property_id = table.Column<Guid>(type: "uuid", nullable: false),
                    room_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bathroom_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    bed_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    furnishing = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    max_occupancy = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_room", x => x.id);
                    table.CheckConstraint("ck_room_bathroom_type", "bathroom_type IN ('unknown', 'attached', 'shared')");
                    table.CheckConstraint("ck_room_bed_type", "bed_type IN ('unknown', 'single', 'super_single', 'queen', 'king', 'bunk', 'none')");
                    table.CheckConstraint("ck_room_furnishing", "furnishing IN ('unknown', 'full', 'partial', 'none')");
                    table.CheckConstraint("ck_room_max_occupancy", "max_occupancy IS NULL OR max_occupancy BETWEEN 1 AND 50");
                    table.CheckConstraint("ck_room_room_type", "room_type IN ('master', 'common', 'junior', 'study', 'studio', 'utility', 'other')");
                    table.ForeignKey(
                        name: "fk_room_property",
                        column: x => x.property_id,
                        principalSchema: "listing",
                        principalTable: "property",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_listing_advertiser_id_state",
                schema: "listing",
                table: "listing",
                columns: new[] { "advertiser_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_listing_expires_at_live",
                schema: "listing",
                table: "listing",
                column: "expires_at",
                filter: "state IN ('active', 'paused')");

            migrationBuilder.CreateIndex(
                name: "ix_listing_property_id",
                schema: "listing",
                table: "listing",
                column: "property_id");

            migrationBuilder.CreateIndex(
                name: "ux_listing_live_offer_key",
                schema: "listing",
                table: "listing",
                column: "offer_key",
                unique: true,
                filter: "state IN ('pending_review', 'active', 'paused')");

            migrationBuilder.CreateIndex(
                name: "ix_listing_publication_listing_id_at",
                schema: "listing",
                table: "listing_publication",
                columns: new[] { "listing_id", "at" });

            migrationBuilder.CreateIndex(
                name: "ix_listing_repost_listing_id_reposted_at",
                schema: "listing",
                table: "listing_repost",
                columns: new[] { "listing_id", "reposted_at" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_unpublished",
                schema: "listing",
                table: "outbox",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_property_advertiser_id",
                schema: "listing",
                table: "property",
                column: "advertiser_id");

            migrationBuilder.CreateIndex(
                name: "ix_room_property_id",
                schema: "listing",
                table: "room",
                column: "property_id");

            // The Core runtime role writes listings (default privileges from 01-init.sh) but must not touch the
            // migrations history (Phase 05 security review M1), and the publication and repost history is append-only.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON listing.__ef_migrations_history FROM shweeain_core;
                    REVOKE UPDATE, DELETE, TRUNCATE ON listing.listing_publication, listing.listing_repost FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA listing FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_publication",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "listing_repost",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "rental_offer",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "room",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "listing",
                schema: "listing");

            migrationBuilder.DropTable(
                name: "property",
                schema: "listing");
        }
    }
}
