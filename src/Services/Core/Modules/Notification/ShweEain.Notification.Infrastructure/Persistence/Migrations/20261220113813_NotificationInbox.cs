using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notification");

            migrationBuilder.CreateTable(
                name: "device",
                schema: "notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    token = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: false),
                    platform = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    language = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_device", x => x.id);
                    table.CheckConstraint("ck_device_language", "language IN ('my', 'en')");
                    table.CheckConstraint("ck_device_platform", "platform IN ('android', 'ios')");
                });

            migrationBuilder.CreateTable(
                name: "notification",
                schema: "notification",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    source_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    push_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    push_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    pushed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notification", x => x.id);
                    table.CheckConstraint("ck_notification_kind", "kind IN ('saved_search_match', 'wanted_match', 'expiry_reminder')");
                    table.CheckConstraint("ck_notification_push_status", "push_status IN ('pending', 'digest', 'sent', 'off', 'muted', 'capped', 'no_device', 'failed')");
                    table.CheckConstraint("ck_notification_pushed", "(push_status = 'sent') = (pushed_at IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "preference",
                schema: "notification",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    push_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    saved_search_alerts = table.Column<bool>(type: "boolean", nullable: false),
                    wanted_alerts = table.Column<bool>(type: "boolean", nullable: false),
                    expiry_reminders = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preference", x => x.user_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_device_user",
                schema: "notification",
                table: "device",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_device_token",
                schema: "notification",
                table: "device",
                column: "token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_created",
                schema: "notification",
                table: "notification",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_notification_push_due",
                schema: "notification",
                table: "notification",
                column: "push_due_at",
                filter: "push_status IN ('pending', 'digest')");

            migrationBuilder.CreateIndex(
                name: "ix_notification_user_created",
                schema: "notification",
                table: "notification",
                columns: new[] { "user_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_notification_user_unread",
                schema: "notification",
                table: "notification",
                column: "user_id",
                filter: "read_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_notification_source_event",
                schema: "notification",
                table: "notification",
                column: "source_event_id",
                unique: true);

            // Core.Api hosts the Notification module (ADR-0016): its runtime role reads and writes the notification schema
            // (rows only; no TRUNCATE, no DDL). Older databases created the schema without granting it.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT USAGE ON SCHEMA notification TO shweeain_core;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA notification TO shweeain_core;
                    ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA notification GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "device",
                schema: "notification");

            migrationBuilder.DropTable(
                name: "notification",
                schema: "notification");

            migrationBuilder.DropTable(
                name: "preference",
                schema: "notification");
        }
    }
}
