using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Town boundaries (used only in SQL, not part of the EF model) and the right to store an address that a member looked
    /// up. Stored addresses can be added by the API, never changed or removed.
    /// </summary>
    public partial class AreaBoundaryAndAddressLookup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE location.area ADD COLUMN boundary geography(MultiPolygon, 4326);");
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT INSERT ON location.postal_lookup TO shweeain_core;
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
                    REVOKE INSERT ON location.postal_lookup FROM shweeain_core;
                  END IF;
                END $$;
                """);
            migrationBuilder.Sql("ALTER TABLE location.area DROP COLUMN boundary;");
        }
    }
}
