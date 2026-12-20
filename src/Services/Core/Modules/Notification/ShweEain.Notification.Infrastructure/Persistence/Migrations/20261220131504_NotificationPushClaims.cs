using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Notification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NotificationPushClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_pushed",
                schema: "notification",
                table: "notification");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "push_claimed_at",
                schema: "notification",
                table: "notification",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "push_id",
                schema: "notification",
                table: "notification",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_notification_user_pushed",
                schema: "notification",
                table: "notification",
                columns: new[] { "user_id", "pushed_at" },
                filter: "push_status = 'sent'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_pushed",
                schema: "notification",
                table: "notification",
                sql: "(push_status = 'sent') = (pushed_at IS NOT NULL AND push_id IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_notification_user_pushed",
                schema: "notification",
                table: "notification");

            migrationBuilder.DropCheckConstraint(
                name: "ck_notification_pushed",
                schema: "notification",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "push_claimed_at",
                schema: "notification",
                table: "notification");

            migrationBuilder.DropColumn(
                name: "push_id",
                schema: "notification",
                table: "notification");

            migrationBuilder.AddCheckConstraint(
                name: "ck_notification_pushed",
                schema: "notification",
                table: "notification",
                sql: "(push_status = 'sent') = (pushed_at IS NOT NULL)");
        }
    }
}
