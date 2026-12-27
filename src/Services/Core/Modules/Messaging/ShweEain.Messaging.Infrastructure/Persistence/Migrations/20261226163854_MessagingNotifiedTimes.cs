using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessagingNotifiedTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "owner_notified_at",
                schema: "messaging",
                table: "conversation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "starter_notified_at",
                schema: "messaging",
                table: "conversation",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "owner_notified_at",
                schema: "messaging",
                table: "conversation");

            migrationBuilder.DropColumn(
                name: "starter_notified_at",
                schema: "messaging",
                table: "conversation");
        }
    }
}
