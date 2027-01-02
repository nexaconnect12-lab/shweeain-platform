using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportReasonDanger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_user_report_reason", schema: "admin", table: "user_report");
            migrationBuilder.AddCheckConstraint(name: "ck_user_report_reason", schema: "admin", table: "user_report", sql: "reason IN ('scam', 'wrong_information', 'already_rented', 'offensive', 'discriminatory', 'spam', 'harassment', 'danger', 'other')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_user_report_reason", schema: "admin", table: "user_report");
            migrationBuilder.AddCheckConstraint(name: "ck_user_report_reason", schema: "admin", table: "user_report", sql: "reason IN ('scam', 'wrong_information', 'already_rented', 'offensive', 'discriminatory', 'spam', 'harassment', 'other')");
        }
    }
}
