using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WizardDraftsAndPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "unit_number_enc",
                schema: "listing",
                table: "property",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "photo_ids",
                schema: "listing",
                table: "listing",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.CreateTable(
                name: "listing_draft",
                schema: "listing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    unit_number_enc = table.Column<byte[]>(type: "bytea", nullable: true),
                    photo_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_listing_draft", x => x.id);
                    table.CheckConstraint("ck_listing_draft_data_size", "octet_length(data::text) <= 65536");
                });

            migrationBuilder.CreateIndex(
                name: "ix_listing_photo_ids",
                schema: "listing",
                table: "listing",
                column: "photo_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_listing_draft_advertiser_id_updated_at",
                schema: "listing",
                table: "listing_draft",
                columns: new[] { "advertiser_id", "updated_at" });

            migrationBuilder.CreateIndex(
                name: "ix_listing_draft_photo_ids",
                schema: "listing",
                table: "listing_draft",
                column: "photo_ids")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_listing_draft_updated_at",
                schema: "listing",
                table: "listing_draft",
                column: "updated_at");

            // Same rule as the other listing tables: the runtime role may write drafts but never truncate them.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE TRUNCATE ON listing.listing_draft FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listing_draft",
                schema: "listing");

            migrationBuilder.DropIndex(
                name: "ix_listing_photo_ids",
                schema: "listing",
                table: "listing");

            migrationBuilder.DropColumn(
                name: "unit_number_enc",
                schema: "listing",
                table: "property");

            migrationBuilder.DropColumn(
                name: "photo_ids",
                schema: "listing",
                table: "listing");
        }
    }
}
