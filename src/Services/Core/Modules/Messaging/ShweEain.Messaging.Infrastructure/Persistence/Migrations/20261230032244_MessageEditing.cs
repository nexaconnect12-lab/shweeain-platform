using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessageEditing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                schema: "messaging",
                table: "message",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "edit_count",
                schema: "messaging",
                table: "message",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "edited_at",
                schema: "messaging",
                table: "message",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "edited_body",
                schema: "messaging",
                table: "message",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "message_edit",
                schema: "messaging",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message_edit", x => new { x.message_id, x.number });
                    table.CheckConstraint("ck_message_edit_body", "char_length(body) BETWEEN 1 AND 10000");
                    table.CheckConstraint("ck_message_edit_number", "number >= 1");
                    table.ForeignKey(
                        name: "fk_message_edit_message",
                        column: x => x.message_id,
                        principalSchema: "messaging",
                        principalTable: "message",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_message_edited",
                schema: "messaging",
                table: "message",
                sql: "(edit_count = 0 AND edited_body IS NULL AND edited_at IS NULL) OR (edit_count > 0 AND char_length(edited_body) BETWEEN 1 AND 10000 AND edited_at IS NOT NULL)");

            // message.body, what was sent first, stays unchangeable; the versions are only ever added.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT UPDATE (edited_body, edited_at, edit_count, deleted_at) ON messaging.message TO shweeain_core;
                    REVOKE UPDATE, DELETE, TRUNCATE ON messaging.message_edit FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "message_edit",
                schema: "messaging");

            migrationBuilder.DropCheckConstraint(
                name: "ck_message_edited",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "edit_count",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "edited_at",
                schema: "messaging",
                table: "message");

            migrationBuilder.DropColumn(
                name: "edited_body",
                schema: "messaging",
                table: "message");
        }
    }
}
