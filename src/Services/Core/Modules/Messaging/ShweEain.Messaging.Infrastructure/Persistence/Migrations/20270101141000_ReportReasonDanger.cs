using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportReasonDanger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_report_reason", schema: "messaging", table: "report");
            migrationBuilder.AddCheckConstraint(name: "ck_report_reason", schema: "messaging", table: "report", sql: "reason IN ('spam', 'scam', 'harassment', 'danger', 'other')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_report_reason", schema: "messaging", table: "report");
            migrationBuilder.AddCheckConstraint(name: "ck_report_reason", schema: "messaging", table: "report", sql: "reason IN ('spam', 'scam', 'harassment', 'other')");
        }
    }
}
