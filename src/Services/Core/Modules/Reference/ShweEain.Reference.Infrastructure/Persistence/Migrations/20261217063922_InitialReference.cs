using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShweEain.Reference.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reference");

            migrationBuilder.CreateTable(
                name: "amenity_category",
                schema: "reference",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amenity_category", x => x.id);
                    table.CheckConstraint("ck_amenity_category_sort_order", "sort_order >= 0");
                });

            migrationBuilder.CreateTable(
                name: "import_run",
                schema: "reference",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    dataset = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    checksum = table.Column<string>(type: "char(64)", nullable: false),
                    synthetic = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    summary = table.Column<string>(type: "jsonb", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_run", x => x.id);
                    table.CheckConstraint("ck_import_run_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                });

            migrationBuilder.CreateTable(
                name: "regulatory_rule",
                schema: "reference",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    property_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    flat_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    min_floor_area_sqm = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    value = table.Column<int>(type: "integer", nullable: false),
                    effective_from = table.Column<DateOnly>(type: "date", nullable: false),
                    effective_to = table.Column<DateOnly>(type: "date", nullable: true),
                    source_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reviewed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    review_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_regulatory_rule", x => x.id);
                    table.CheckConstraint("ck_regulatory_rule_approved_reviewed", "review_status <> 'approved' OR reviewed_on IS NOT NULL");
                    table.CheckConstraint("ck_regulatory_rule_area", "min_floor_area_sqm IS NULL OR min_floor_area_sqm > 0");
                    table.CheckConstraint("ck_regulatory_rule_country", "country_code ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_regulatory_rule_dates", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_regulatory_rule_kind", "kind IN ('max_occupancy', 'min_lease_months')");
                    table.CheckConstraint("ck_regulatory_rule_review_status", "review_status IN ('pending', 'approved', 'rejected')");
                    table.CheckConstraint("ck_regulatory_rule_value", "value BETWEEN 1 AND 1000");
                });

            migrationBuilder.CreateTable(
                name: "amenity",
                schema: "reference",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    category_id = table.Column<int>(type: "integer", nullable: false),
                    icon_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_amenity", x => x.id);
                    table.CheckConstraint("ck_amenity_sort_order", "sort_order >= 0");
                    table.ForeignKey(
                        name: "fk_amenity_category",
                        column: x => x.category_id,
                        principalSchema: "reference",
                        principalTable: "amenity_category",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_amenity_category_id",
                schema: "reference",
                table: "amenity",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ux_amenity_key",
                schema: "reference",
                table: "amenity",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_amenity_category_key",
                schema: "reference",
                table: "amenity_category",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_import_run_dataset_version",
                schema: "reference",
                table: "import_run",
                columns: new[] { "dataset", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_regulatory_rule_scope",
                schema: "reference",
                table: "regulatory_rule",
                columns: new[] { "country_code", "kind", "property_type" });

            migrationBuilder.CreateIndex(
                name: "ux_regulatory_rule_key",
                schema: "reference",
                table: "regulatory_rule",
                column: "key",
                unique: true);

            // The Core runtime role only reads reference data (through the module API). Imports and migrations run as
            // the owner. Revokes the write grants that 01-init.sh's default privileges give, including on the
            // migrations history (Phase 05 security review M1).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON ALL TABLES IN SCHEMA reference FROM shweeain_core;
                    REVOKE USAGE ON ALL SEQUENCES IN SCHEMA reference FROM shweeain_core;
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_owner') THEN
                      ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA reference REVOKE INSERT, UPDATE, DELETE ON TABLES FROM shweeain_core;
                      ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA reference REVOKE USAGE ON SEQUENCES FROM shweeain_core;
                    END IF;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "amenity",
                schema: "reference");

            migrationBuilder.DropTable(
                name: "import_run",
                schema: "reference");

            migrationBuilder.DropTable(
                name: "regulatory_rule",
                schema: "reference");

            migrationBuilder.DropTable(
                name: "amenity_category",
                schema: "reference");
        }
    }
}
