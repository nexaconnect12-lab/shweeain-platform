using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Profile.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdvertiserOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "advertiser_profile",
                schema: "profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    cea_number = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    declarations_version = table.Column<int>(type: "integer", nullable: true),
                    declarations_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    email_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_advertiser_profile", x => x.user_id);
                    table.CheckConstraint("ck_advertiser_profile_cea", "(advertiser_type = 'agent') = (cea_number IS NOT NULL)");
                    table.CheckConstraint("ck_advertiser_profile_declarations", "(declarations_version IS NULL) = (declarations_accepted_at IS NULL)");
                    table.CheckConstraint("ck_advertiser_profile_kind", "advertiser_type IN ('owner', 'authorised_tenant', 'agent')");
                });

            migrationBuilder.CreateTable(
                name: "contact_channel",
                schema: "profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    value = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    show_on_listings = table.Column<bool>(type: "boolean", nullable: false),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    code_hash = table.Column<byte[]>(type: "bytea", nullable: true),
                    code_salt = table.Column<byte[]>(type: "bytea", nullable: true),
                    code_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    code_attempts = table.Column<int>(type: "integer", nullable: false),
                    code_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    send_count = table.Column<int>(type: "integer", nullable: false),
                    send_window_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contact_channel", x => x.id);
                    table.CheckConstraint("ck_contact_channel_code", "(code_hash IS NULL) = (code_expires_at IS NULL) AND (code_hash IS NULL) = (code_salt IS NULL)");
                    table.CheckConstraint("ck_contact_channel_counts", "code_attempts >= 0 AND send_count >= 0");
                    table.CheckConstraint("ck_contact_channel_kind", "kind IN ('phone', 'whatsapp', 'telegram', 'viber')");
                });

            migrationBuilder.CreateTable(
                name: "declaration_acceptance",
                schema: "profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_declaration_acceptance", x => new { x.user_id, x.version, x.accepted_at });
                    table.CheckConstraint("ck_declaration_acceptance_version", "version > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ux_contact_channel_user_id_kind_value",
                schema: "profile",
                table: "contact_channel",
                columns: new[] { "user_id", "kind", "value" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "advertiser_profile",
                schema: "profile");

            migrationBuilder.DropTable(
                name: "contact_channel",
                schema: "profile");

            migrationBuilder.DropTable(
                name: "declaration_acceptance",
                schema: "profile");
        }
    }
}
