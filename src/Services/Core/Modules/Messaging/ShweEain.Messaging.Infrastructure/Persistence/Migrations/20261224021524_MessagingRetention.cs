using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessagingRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_conversation_last_message",
                schema: "messaging",
                table: "conversation",
                column: "last_message_at");

            migrationBuilder.CreateIndex(
                name: "ix_contact_reveal_revealed",
                schema: "messaging",
                table: "contact_reveal",
                column: "revealed_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_conversation_last_message",
                schema: "messaging",
                table: "conversation");

            migrationBuilder.DropIndex(
                name: "ix_contact_reveal_revealed",
                schema: "messaging",
                table: "contact_reveal");
        }
    }
}
