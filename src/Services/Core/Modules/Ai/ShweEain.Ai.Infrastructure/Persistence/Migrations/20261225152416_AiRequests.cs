using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Ai.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AiRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "ai");

            migrationBuilder.CreateTable(
                name: "request",
                schema: "ai",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    task = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    cost_micros = table.Column<long>(type: "bigint", nullable: false),
                    input_tokens = table.Column<int>(type: "integer", nullable: true),
                    output_tokens = table.Column<int>(type: "integer", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request", x => x.id);
                    table.CheckConstraint("ck_request_cost", "cost_micros >= 0 AND (status <> 'failed' OR cost_micros = 0)");
                    table.CheckConstraint("ck_request_finished", "(status = 'started') = (finished_at IS NULL)");
                    table.CheckConstraint("ck_request_status", "status IN ('started', 'completed', 'rejected', 'unanswered', 'failed')");
                    table.CheckConstraint("ck_request_task", "task IN ('write', 'translate', 'improve')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_request_started_at",
                schema: "ai",
                table: "request",
                column: "started_at");

            migrationBuilder.CreateIndex(
                name: "ix_request_user_started_at",
                schema: "ai",
                table: "request",
                columns: new[] { "user_id", "started_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "request",
                schema: "ai");
        }
    }
}
