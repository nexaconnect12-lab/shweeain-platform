using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessagingConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "messaging");

            migrationBuilder.CreateTable(
                name: "contact_reveal",
                schema: "messaging",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    listing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    advertiser_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revealed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contact_reveal", x => new { x.user_id, x.listing_id });
                });

            migrationBuilder.CreateTable(
                name: "conversation",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    title_my = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_message_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seq = table.Column<long>(type: "bigint", nullable: false),
                    starter_read_seq = table.Column<long>(type: "bigint", nullable: false),
                    owner_read_seq = table.Column<long>(type: "bigint", nullable: false),
                    starter_notified_seq = table.Column<long>(type: "bigint", nullable: false),
                    owner_notified_seq = table.Column<long>(type: "bigint", nullable: false),
                    starter_hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    owner_hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation", x => x.id);
                    table.CheckConstraint("ck_conversation_participants", "starter_id <> owner_id");
                    table.CheckConstraint("ck_conversation_seq", "last_seq >= 0 AND starter_read_seq BETWEEN 0 AND last_seq AND owner_read_seq BETWEEN 0 AND last_seq AND starter_notified_seq BETWEEN 0 AND last_seq AND owner_notified_seq BETWEEN 0 AND last_seq");
                    table.CheckConstraint("ck_conversation_subject_kind", "subject_kind IN ('listing', 'wanted_request')");
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "messaging",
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
                name: "report",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reporter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reported_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    message_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    evidence = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_report", x => x.id);
                    table.CheckConstraint("ck_report_reason", "reason IN ('spam', 'scam', 'harassment', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "message",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<long>(type: "bigint", nullable: false),
                    sender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<string>(type: "text", nullable: false),
                    sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_message", x => x.id);
                    table.CheckConstraint("ck_message_body", "char_length(body) BETWEEN 1 AND 10000");
                    table.CheckConstraint("ck_message_seq", "seq >= 1");
                    table.ForeignKey(
                        name: "fk_message_conversation",
                        column: x => x.conversation_id,
                        principalSchema: "messaging",
                        principalTable: "conversation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_contact_reveal_advertiser",
                schema: "messaging",
                table: "contact_reveal",
                column: "advertiser_id");

            migrationBuilder.CreateIndex(
                name: "ix_contact_reveal_user_recent",
                schema: "messaging",
                table: "contact_reveal",
                columns: new[] { "user_id", "revealed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_owner_recent",
                schema: "messaging",
                table: "conversation",
                columns: new[] { "owner_id", "last_message_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_starter_created",
                schema: "messaging",
                table: "conversation",
                columns: new[] { "starter_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_conversation_starter_recent",
                schema: "messaging",
                table: "conversation",
                columns: new[] { "starter_id", "last_message_at", "id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "ux_conversation_subject_starter",
                schema: "messaging",
                table: "conversation",
                columns: new[] { "subject_kind", "subject_id", "starter_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_message_conversation_seq",
                schema: "messaging",
                table: "message",
                columns: new[] { "conversation_id", "seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_unpublished",
                schema: "messaging",
                table: "outbox",
                column: "occurred_at",
                filter: "published_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_report_reported",
                schema: "messaging",
                table: "report",
                columns: new[] { "reported_user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_report_reporter",
                schema: "messaging",
                table: "report",
                column: "reporter_id");
            // Core.Api hosts the Messaging module (ADR-0017): its runtime role reads and writes the messaging schema
            // (rows only; no TRUNCATE, no DDL). The schema exists from database init without grants to it.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT USAGE ON SCHEMA messaging TO shweeain_core;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA messaging TO shweeain_core;
                    ALTER DEFAULT PRIVILEGES FOR ROLE shweeain_owner IN SCHEMA messaging GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO shweeain_core;
                    -- The migration history is the owner's; messages and reports are never changed after they are written.
                    REVOKE INSERT, UPDATE, DELETE, TRUNCATE ON messaging.__ef_migrations_history FROM shweeain_core;
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA messaging FROM shweeain_core;
                    REVOKE UPDATE ON messaging.message, messaging.report FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contact_reveal",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "message",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "report",
                schema: "messaging");

            migrationBuilder.DropTable(
                name: "conversation",
                schema: "messaging");
        }
    }
}
