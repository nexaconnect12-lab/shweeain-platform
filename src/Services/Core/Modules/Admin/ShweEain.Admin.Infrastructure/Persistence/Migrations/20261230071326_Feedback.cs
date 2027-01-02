using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Feedback : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "feedback",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    topic = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    has_screenshot = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    done_by = table.Column<Guid>(type: "uuid", nullable: true),
                    done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feedback", x => x.id);
                    table.CheckConstraint("ck_feedback_done", "(status = 'done') = (done_at IS NOT NULL) AND (status = 'done') = (done_by IS NOT NULL)");
                    table.CheckConstraint("ck_feedback_language", "language IN ('my', 'en')");
                    table.CheckConstraint("ck_feedback_status", "status IN ('new', 'done')");
                    table.CheckConstraint("ck_feedback_topic", "topic IN ('problem', 'idea', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "feedback_screenshot",
                schema: "admin",
                columns: table => new
                {
                    feedback_id = table.Column<Guid>(type: "uuid", nullable: false),
                    jpeg = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feedback_screenshot", x => x.feedback_id);
                    table.ForeignKey(
                        name: "fk_feedback_screenshot",
                        column: x => x.feedback_id,
                        principalSchema: "admin",
                        principalTable: "feedback",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_feedback_created",
                schema: "admin",
                table: "feedback",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_feedback_queue",
                schema: "admin",
                table: "feedback",
                columns: new[] { "status", "created_at", "id" });

            // The runtime role marks feedback as done and erases old ones; what people wrote never changes.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE UPDATE, TRUNCATE ON admin.feedback, admin.feedback_screenshot FROM shweeain_core;
                    GRANT SELECT, INSERT, DELETE ON admin.feedback, admin.feedback_screenshot TO shweeain_core;
                    GRANT UPDATE (status, done_by, done_at) ON admin.feedback TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "feedback_screenshot",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "feedback",
                schema: "admin");
        }
    }
}
