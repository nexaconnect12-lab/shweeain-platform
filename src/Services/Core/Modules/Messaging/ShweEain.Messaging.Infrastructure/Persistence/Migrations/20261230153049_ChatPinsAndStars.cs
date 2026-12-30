using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChatPinsAndStars : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "recipient_starred_at",
                schema: "messaging",
                table: "message",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sender_starred_at",
                schema: "messaging",
                table: "message",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "owner_pinned_at",
                schema: "messaging",
                table: "conversation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "starter_pinned_at",
                schema: "messaging",
                table: "conversation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_message_starred",
                schema: "messaging",
                table: "message",
                column: "conversation_id",
                filter: "sender_starred_at IS NOT NULL OR recipient_starred_at IS NOT NULL");

            // Sent messages stay unchangeable for the service: only named columns may be updated.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT UPDATE (sender_starred_at, recipient_starred_at) ON messaging.message TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_message_starred",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "recipient_starred_at",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "sender_starred_at",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "owner_pinned_at",
                schema: "messaging",
                table: "conversation");

            migrationBuilder.DropColumn(
                name: "starter_pinned_at",
                schema: "messaging",
                table: "conversation");
        }
    }
}
