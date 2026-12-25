using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PortalEditing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "location",
                table: "transit_station",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "location",
                table: "transit_line",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "location",
                table: "area",
                type: "timestamp with time zone",
                nullable: true);

            // The Core runtime role was read-only here. The portal needs exactly these rights: no deletes, no keys, no
            // countries, postal codes or rules (ADR-0022).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT INSERT ON location.area, location.transit_line, location.transit_station, location.transit_station_line, location.import_run, location.outbox TO shweeain_core;
                    GRANT UPDATE (name_en, name_my, parent_id, edited_at) ON location.area TO shweeain_core;
                    GRANT UPDATE (name_en, name_my, transport_type, colour, sort_order, edited_at) ON location.transit_line TO shweeain_core;
                    GRANT UPDATE (name_en, name_my, location, opened_on, closed_on, edited_at) ON location.transit_station TO shweeain_core;
                    GRANT UPDATE (station_code, sequence), DELETE ON location.transit_station_line TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT ON location.area, location.transit_line, location.transit_station, location.transit_station_line, location.import_run, location.outbox FROM shweeain_core;
                    REVOKE UPDATE (name_en, name_my, parent_id, edited_at) ON location.area FROM shweeain_core;
                    REVOKE UPDATE (name_en, name_my, transport_type, colour, sort_order, edited_at) ON location.transit_line FROM shweeain_core;
                    REVOKE UPDATE (name_en, name_my, location, opened_on, closed_on, edited_at) ON location.transit_station FROM shweeain_core;
                    REVOKE UPDATE (station_code, sequence), DELETE ON location.transit_station_line FROM shweeain_core;
                  END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "location",
                table: "transit_station");

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "location",
                table: "transit_line");

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "location",
                table: "area");
        }
    }
}
