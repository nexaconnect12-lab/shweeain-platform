using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationModerationNotice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification",
                sql: "kind IN ('saved_search_match', 'wanted_match', 'expiry_reminder', 'message_received', 'moderation_notice')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_kind",
                schema: "notification",
                table: "notification",
                sql: "kind IN ('saved_search_match', 'wanted_match', 'expiry_reminder', 'message_received')");
        }
    }
}
