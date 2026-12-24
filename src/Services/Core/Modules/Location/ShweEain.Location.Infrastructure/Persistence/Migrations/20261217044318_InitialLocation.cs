using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "location");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "country",
                schema: "location",
                columns: table => new
                {
                    code = table.Column<string>(type: "char(2)", nullable: false),
                    currency_code = table.Column<string>(type: "char(3)", nullable: false),
                    time_zone_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    postal_code_pattern = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    address_format = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    default_languages = table.Column<List<string>>(type: "text[]", nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_country", x => x.code);
                    table.CheckConstraint("ck_country_code", "code ~ '^[A-Z]{2}$'");
                    table.CheckConstraint("ck_country_currency", "currency_code ~ '^[A-Z]{3}$'");
                });

            migrationBuilder.CreateTable(
                name: "import_run",
                schema: "location",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    dataset = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    checksum = table.Column<string>(type: "char(64)", nullable: false),
                    synthetic = table.Column<bool>(type: "boolean", nullable: false),
                    source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    summary = table.Column<string>(type: "jsonb", nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_run", x => x.id);
                    table.CheckConstraint("ck_import_run_checksum", "checksum ~ '^[0-9a-f]{64}$'");
                });

            migrationBuilder.CreateTable(
                name: "area",
                schema: "location",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    parent_id = table.Column<int>(type: "integer", nullable: true),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_area", x => x.id);
                    table.CheckConstraint("ck_area_type", "type IN ('region', 'planning_area', 'district')");
                    table.ForeignKey(
                        name: "fk_area_country",
                        column: x => x.country_code,
                        principalSchema: "location",
                        principalTable: "country",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_area_parent",
                        column: x => x.parent_id,
                        principalSchema: "location",
                        principalTable: "area",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "postal_lookup",
                schema: "location",
                columns: table => new
                {
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    postal_code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    block = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    street = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    building = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    location = table.Column<Point>(type: "geography(Point, 4326)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_postal_lookup", x => new { x.country_code, x.postal_code });
                    table.ForeignKey(
                        name: "fk_postal_lookup_country",
                        column: x => x.country_code,
                        principalSchema: "location",
                        principalTable: "country",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transit_line",
                schema: "location",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    code = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    transport_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    colour = table.Column<string>(type: "char(7)", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_line", x => x.id);
                    table.CheckConstraint("ck_transit_line_colour", "colour ~ '^#[0-9A-F]{6}$'");
                    table.CheckConstraint("ck_transit_line_transport_type", "transport_type IN ('mrt', 'lrt')");
                    table.ForeignKey(
                        name: "fk_transit_line_country",
                        column: x => x.country_code,
                        principalSchema: "location",
                        principalTable: "country",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transit_station",
                schema: "location",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    location = table.Column<Point>(type: "geography(Point, 4326)", nullable: false),
                    opened_on = table.Column<DateOnly>(type: "date", nullable: false),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_station", x => x.id);
                    table.CheckConstraint("ck_transit_station_dates", "closed_on IS NULL OR closed_on > opened_on");
                    table.ForeignKey(
                        name: "fk_transit_station_country",
                        column: x => x.country_code,
                        principalSchema: "location",
                        principalTable: "country",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transit_station_line",
                schema: "location",
                columns: table => new
                {
                    station_id = table.Column<int>(type: "integer", nullable: false),
                    line_id = table.Column<int>(type: "integer", nullable: false),
                    station_code = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_station_line", x => new { x.station_id, x.line_id });
                    table.CheckConstraint("ck_transit_station_line_sequence", "sequence >= 1");
                    table.ForeignKey(
                        name: "fk_transit_station_line_line",
                        column: x => x.line_id,
                        principalSchema: "location",
                        principalTable: "transit_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_transit_station_line_station",
                        column: x => x.station_id,
                        principalSchema: "location",
                        principalTable: "transit_station",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_area_parent",
                schema: "location",
                table: "area",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ux_area_country_key",
                schema: "location",
                table: "area",
                columns: new[] { "country_code", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_import_run_dataset_version",
                schema: "location",
                table: "import_run",
                columns: new[] { "dataset", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_postal_lookup_location",
                schema: "location",
                table: "postal_lookup",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ux_transit_line_country_code",
                schema: "location",
                table: "transit_line",
                columns: new[] { "country_code", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_transit_station_location",
                schema: "location",
                table: "transit_station",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ux_transit_station_country_key",
                schema: "location",
                table: "transit_station",
                columns: new[] { "country_code", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_transit_station_line_code",
                schema: "location",
                table: "transit_station_line",
                columns: new[] { "line_id", "station_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_transit_station_line_sequence",
                schema: "location",
                table: "transit_station_line",
                columns: new[] { "line_id", "sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "area",
                schema: "location");

            migrationBuilder.DropTable(
                name: "import_run",
                schema: "location");

            migrationBuilder.DropTable(
                name: "postal_lookup",
                schema: "location");

            migrationBuilder.DropTable(
                name: "transit_station_line",
                schema: "location");

            migrationBuilder.DropTable(
                name: "transit_line",
                schema: "location");

            migrationBuilder.DropTable(
                name: "transit_station",
                schema: "location");

            migrationBuilder.DropTable(
                name: "country",
                schema: "location");
        }
    }
}
