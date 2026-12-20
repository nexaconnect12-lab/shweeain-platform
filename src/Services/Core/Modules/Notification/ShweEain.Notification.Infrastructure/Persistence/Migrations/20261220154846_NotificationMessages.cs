using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification");

            migrationBuilder.AddColumn<bool>(
                name: "messages",
                schema: "notification",
                table: "preference",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification",
                sql: "kind IN ('saved_search_match', 'wanted_match', 'expiry_reminder', 'message_received')");

            // The migration history is the owner's (Phase 17 security review, as in the other modules).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON notification.__ef_migrations_history FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA notification FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "messages",
                schema: "notification",
                table: "preference");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification",
                sql: "kind IN ('saved_search_match', 'wanted_match', 'expiry_reminder')");
        }
    }
}
