using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Reference.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PortalEditing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "reference",
                table: "amenity",
                type: "timestamp with time zone",
                nullable: true);

            // The Core runtime role was read-only here. The portal needs exactly these rights: no deletes, no keys, no
            // countries, postal codes or rules (ADR-0022).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT INSERT ON reference.amenity, reference.import_run TO shweeain_core;
                    GRANT UPDATE (category_id, name_en, name_my, is_active, sort_order, edited_at) ON reference.amenity TO shweeain_core;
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
                    REVOKE INSERT ON reference.amenity, reference.import_run FROM shweeain_core;
                    REVOKE UPDATE (category_id, name_en, name_my, is_active, sort_order, edited_at) ON reference.amenity FROM shweeain_core;
                  END IF;
                END $$;
                """);

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "reference",
                table: "amenity");
        }
    }
}
