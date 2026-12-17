using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SearchLocationReplica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "area",
                schema: "search",
                columns: table => new
                {
                    area_id = table.Column<int>(type: "integer", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    parent_id = table.Column<int>(type: "integer", nullable: true),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    last_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_area", x => x.area_id);
                    table.CheckConstraint("ck_area_type", "type IN ('region', 'planning_area', 'district')");
                });

            migrationBuilder.CreateTable(
                name: "listing_station_distance",
                schema: "search",
                columns: table => new
                {
                    station_id = table.Column<int>(type: "integer", nullable: false),
                    distance_m = table.Column<int>(type: "integer", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_station_distance", x => new { x.station_id, x.distance_m, x.listing_id });
                    table.CheckConstraint("ck_listing_station_distance_m", "distance_m >= 0");
                });

            migrationBuilder.CreateTable(
                name: "postal_point",
                schema: "search",
                columns: table => new
                {
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    postal_code = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    location = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    area_id = table.Column<int>(type: "integer", nullable: true),
                    last_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_postal_point", x => new { x.country_code, x.postal_code });
                });

            migrationBuilder.CreateTable(
                name: "transit_line",
                schema: "search",
                columns: table => new
                {
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    code = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    line_id = table.Column<int>(type: "integer", nullable: false),
                    transport_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    colour = table.Column<string>(type: "char(7)", nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    last_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_line", x => new { x.country_code, x.code });
                    table.CheckConstraint("ck_transit_line_colour", "colour ~ '^#[0-9A-F]{6}$'");
                    table.CheckConstraint("ck_transit_line_transport_type", "transport_type IN ('mrt', 'lrt')");
                });

            migrationBuilder.CreateTable(
                name: "transit_station",
                schema: "search",
                columns: table => new
                {
                    station_id = table.Column<int>(type: "integer", nullable: false),
                    country_code = table.Column<string>(type: "char(2)", nullable: false),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_en = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    name_my = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    location = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    opened_on = table.Column<DateOnly>(type: "date", nullable: false),
                    closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                    last_version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_station", x => x.station_id);
                    table.CheckConstraint("ck_transit_station_dates", "closed_on IS NULL OR closed_on > opened_on");
                });

            migrationBuilder.CreateTable(
                name: "transit_station_line",
                schema: "search",
                columns: table => new
                {
                    station_id = table.Column<int>(type: "integer", nullable: false),
                    line_code = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    station_code = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_transit_station_line", x => new { x.station_id, x.line_code });
                    table.CheckConstraint("ck_transit_station_line_sequence", "sequence >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "ix_rli_area_id",
                schema: "search",
                table: "room_listing_index",
                column: "area_id");

            migrationBuilder.CreateIndex(
                name: "ix_rli_postal_code",
                schema: "search",
                table: "room_listing_index",
                columns: new[] { "country_code", "postal_code" });

            migrationBuilder.CreateIndex(
                name: "ix_area_parent_id",
                schema: "search",
                table: "area",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_listing_station_distance_listing_id",
                schema: "search",
                table: "listing_station_distance",
                column: "listing_id");

            migrationBuilder.CreateIndex(
                name: "ix_transit_station_country_code",
                schema: "search",
                table: "transit_station",
                column: "country_code");

            migrationBuilder.CreateIndex(
                name: "ix_transit_station_location",
                schema: "search",
                table: "transit_station",
                column: "location")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_transit_station_line_line_code",
                schema: "search",
                table: "transit_station_line",
                column: "line_code");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "area",
                schema: "search");

            migrationBuilder.DropTable(
                name: "listing_station_distance",
                schema: "search");

            migrationBuilder.DropTable(
                name: "postal_point",
                schema: "search");

            migrationBuilder.DropTable(
                name: "transit_line",
                schema: "search");

            migrationBuilder.DropTable(
                name: "transit_station",
                schema: "search");

            migrationBuilder.DropTable(
                name: "transit_station_line",
                schema: "search");

            migrationBuilder.DropIndex(
                name: "ix_rli_area_id",
                schema: "search",
                table: "room_listing_index");

            migrationBuilder.DropIndex(
                name: "ix_rli_postal_code",
                schema: "search",
                table: "room_listing_index");
        }
    }
}
