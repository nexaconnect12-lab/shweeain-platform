using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Media.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialMedia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "media");

            migrationBuilder.CreateTable(
                name: "media_asset",
                schema: "media",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_hash = table.Column<string>(type: "char(64)", nullable: false),
                    original_bytes = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_media_asset", x => x.id);
                    table.CheckConstraint("ck_media_asset_content_hash", "content_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_media_asset_original_bytes", "original_bytes > 0");
                });

            migrationBuilder.CreateTable(
                name: "media_variant",
                schema: "media",
                columns: table => new
                {
                    name = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    asset_id = table.Column<Guid>(type: "uuid", nullable: false),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    bytes = table.Column<int>(type: "integer", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_media_variant", x => new { x.asset_id, x.name });
                    table.CheckConstraint("ck_media_variant_name", "name IN ('thumb', 'medium', 'large')");
                    table.CheckConstraint("ck_media_variant_size", "width > 0 AND height > 0 AND bytes > 0");
                    table.ForeignKey(
                        name: "fk_media_variant_media_asset",
                        column: x => x.asset_id,
                        principalSchema: "media",
                        principalTable: "media_asset",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_content_hash",
                schema: "media",
                table: "media_asset",
                column: "content_hash");

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_created_at",
                schema: "media",
                table: "media_asset",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_media_asset_owner_id",
                schema: "media",
                table: "media_asset",
                column: "owner_id");

            // The Core runtime role reads and writes media rows (default privileges from 01-init.sh) but must not touch the
            // migrations history or truncate tables.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON media.__ef_migrations_history FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA media FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "media_variant",
                schema: "media");

            migrationBuilder.DropTable(
                name: "media_asset",
                schema: "media");
        }
    }
}
