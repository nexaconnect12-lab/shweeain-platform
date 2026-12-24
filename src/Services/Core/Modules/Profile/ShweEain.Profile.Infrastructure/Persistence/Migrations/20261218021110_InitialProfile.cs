using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Profile.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "profile");

            migrationBuilder.CreateTable(
                name: "deleted_account",
                schema: "profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_deleted_account", x => x.user_id);
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    event_version = table.Column<int>(type: "integer", nullable: false),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: false),
                    aggregate_version = table.Column<long>(type: "bigint", nullable: false),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox", x => x.id);
                    table.CheckConstraint("ck_outbox_priority", "priority IN ('normal', 'visibility')");
                });

            migrationBuilder.CreateTable(
                name: "user_block",
                schema: "profile",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blocked_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_listing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_block", x => x.id);
                    table.CheckConstraint("ck_user_block_not_self", "user_id <> blocked_user_id");
                });

            migrationBuilder.CreateTable(
                name: "user_profile",
                schema: "profile",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    appearance = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    marketing_consent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    blocks_version = table.Column<long>(type: "bigint", nullable: false),
                    deletion_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deletion_scheduled_for = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deletion_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deletion_listings_hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    deletion_attempts = table.Column<int>(type: "integer", nullable: false),
                    deletion_retry_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    notify_listing_reminders = table.Column<bool>(type: "boolean", nullable: false),
                    notify_messages = table.Column<bool>(type: "boolean", nullable: false),
                    notify_saved_search_alerts = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_profile", x => x.user_id);
                    table.CheckConstraint("ck_user_profile_appearance", "appearance IN ('system', 'light', 'dark')");
                    table.CheckConstraint("ck_user_profile_blocks_version", "blocks_version >= 0");
                    table.CheckConstraint("ck_user_profile_deletion", "(deletion_requested_at IS NULL) = (deletion_scheduled_for IS NULL) AND (deletion_started_at IS NULL OR deletion_scheduled_for IS NOT NULL)");
                    table.CheckConstraint("ck_user_profile_deletion_attempts", "deletion_attempts >= 0");
                    table.CheckConstraint("ck_user_profile_language", "language IN ('my', 'en')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_unpublished",
                schema: "profile",
                table: "outbox",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_user_block_user_id_blocked_user_id",
                schema: "profile",
                table: "user_block",
                columns: new[] { "user_id", "blocked_user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_profile_deletion_due",
                schema: "profile",
                table: "user_profile",
                column: "deletion_scheduled_for",
                filter: "deletion_scheduled_for IS NOT NULL");

            // The Core runtime role writes profiles (default privileges from 01-init.sh) but must not touch the
            // migrations history (Phase 05 security review M1), and a deleted-account record is never changed or
            // removed by the application: losing it would let a still-valid token recreate the profile.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON profile.__ef_migrations_history FROM shweeain_core;
                    REVOKE UPDATE, DELETE, TRUNCATE ON profile.deleted_account FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA profile FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deleted_account",
                schema: "profile");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "profile");

            migrationBuilder.DropTable(
                name: "user_block",
                schema: "profile");

            migrationBuilder.DropTable(
                name: "user_profile",
                schema: "profile");
        }
    }
}
