using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Location.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LocationOutboxAndPostalArea : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "area_id",
                schema: "location",
                table: "postal_lookup",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "location",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    event_version = table.Column<int>(type: "integer", nullable: false),
                    aggregate_key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_postal_lookup_area_id",
                schema: "location",
                table: "postal_lookup",
                column: "area_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_unpublished",
                schema: "location",
                table: "outbox",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_postal_lookup_area",
                schema: "location",
                table: "postal_lookup",
                column: "area_id",
                principalSchema: "location",
                principalTable: "area",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // The Core runtime role stays read-only on location (LineConstraintsAndReadOnlyRuntime), except that its outbox
            // relay marks rows as published.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT UPDATE (published_at, attempts) ON location.outbox TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_postal_lookup_area",
                schema: "location",
                table: "postal_lookup");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "location");

            migrationBuilder.DropIndex(
                name: "ix_postal_lookup_area_id",
                schema: "location",
                table: "postal_lookup");

            migrationBuilder.DropColumn(
                name: "area_id",
                schema: "location",
                table: "postal_lookup");
        }
    }
}
