using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessageActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "hidden_for_recipient",
                schema: "messaging",
                table: "message",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "hidden_for_sender",
                schema: "messaging",
                table: "message",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "recipient_reaction",
                schema: "messaging",
                table: "message",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reply_to_seq",
                schema: "messaging",
                table: "message",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sender_reaction",
                schema: "messaging",
                table: "message",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_recipient_reaction",
                schema: "messaging",
                table: "message",
                sql: "recipient_reaction IN ('like', 'love', 'laugh', 'wow', 'sad', 'thanks')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_reply_to",
                schema: "messaging",
                table: "message",
                sql: "reply_to_seq BETWEEN 1 AND seq - 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_sender_reaction",
                schema: "messaging",
                table: "message",
                sql: "sender_reaction IN ('like', 'love', 'laugh', 'wow', 'sad', 'thanks')");

            // Sent messages stay unchangeable for the service (MessagingConversations): only these columns may be updated.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT UPDATE (sender_reaction, recipient_reaction, hidden_for_sender, hidden_for_recipient) ON messaging.message TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_message_recipient_reaction",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropCheckConstraint(
                name: "ck_message_reply_to",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropCheckConstraint(
                name: "ck_message_sender_reaction",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "hidden_for_recipient",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "hidden_for_sender",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "recipient_reaction",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "reply_to_seq",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "sender_reaction",
                schema: "messaging",
                table: "message");
        }
    }
}
