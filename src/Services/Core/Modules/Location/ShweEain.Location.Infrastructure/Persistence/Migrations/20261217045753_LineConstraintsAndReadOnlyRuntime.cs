using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// 1. Station code and sequence uniqueness per line become DEFERRABLE constraints (checked at commit), so a dataset
    ///    version can swap or shift codes and sequences (Phase 05 review).
    /// 2. The Core runtime role keeps read-only access to the location schema: it serves lookups only, while imports
    ///    and migrations run as the owner. Without this, default privileges from 01-init.sh would let a compromised
    ///    runtime rewrite master data, import history or the migrations history (security review M1). Write grants
    ///    come back per table when admin master-data editing needs them (Phase 20).
    /// </summary>
    public partial class LineConstraintsAndReadOnlyRuntime : Migration
    {
        private const string RevokeRuntimeWrites = """
            DO $$
            BEGIN
              IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON ALL TABLES IN SCHEMA location FROM shweeain_core;
                REVOKE USAGE ON ALL SEQUENCES IN SCHEMA location FROM shweeain_core;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_owner') THEN
                  ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA location
                    REVOKE INSERT, UPDATE, DELETE ON TABLES FROM shweeain_core;
                  ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA location
                    REVOKE USAGE ON SEQUENCES FROM shweeain_core;
                END IF;
              END IF;
            END $$;
            """;

        private const string RestoreRuntimeWrites = """
            DO $$
            BEGIN
              IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                GRANT INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA location TO shweeain_core;
                GRANT USAGE ON ALL SEQUENCES IN SCHEMA location TO shweeain_core;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_owner') THEN
                  ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA location
                    GRANT INSERT, UPDATE, DELETE ON TABLES TO shweeain_core;
                  ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA location
                    GRANT USAGE ON SEQUENCES TO shweeain_core;
                END IF;
              END IF;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_transit_station_line_code",
                schema: "location",
                table: "transit_station_line");

            migrationBuilder.DropIndex(
                name: "ux_transit_station_line_sequence",
                schema: "location",
                table: "transit_station_line");

            migrationBuilder.CreateIndex(
                name: "ix_transit_station_line_line_id",
                schema: "location",
                table: "transit_station_line",
                column: "line_id");

            migrationBuilder.Sql("""
                ALTER TABLE location.transit_station_line
                  ADD CONSTRAINT uq_transit_station_line_code UNIQUE (line_id, station_code) DEFERRABLE INITIALLY DEFERRED,
                  ADD CONSTRAINT uq_transit_station_line_sequence UNIQUE (line_id, sequence) DEFERRABLE INITIALLY DEFERRED;
                """);

            migrationBuilder.Sql(RevokeRuntimeWrites);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RestoreRuntimeWrites);

            migrationBuilder.Sql("""
                ALTER TABLE location.transit_station_line
                  DROP CONSTRAINT uq_transit_station_line_code,
                  DROP CONSTRAINT uq_transit_station_line_sequence;
                """);

            migrationBuilder.DropIndex(
                name: "ix_transit_station_line_line_id",
                schema: "location",
                table: "transit_station_line");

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
    }
}
