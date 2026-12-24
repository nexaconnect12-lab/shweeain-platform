using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminCaseAbout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "about_id",
                schema: "admin",
                table: "report_case",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "about_kind",
                schema: "admin",
                table: "report_case",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_report_case_about",
                schema: "admin",
                table: "report_case",
                column: "about_id",
                filter: "about_id IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_report_case_about",
                schema: "admin",
                table: "report_case");

            migrationBuilder.DropColumn(
                name: "about_id",
                schema: "admin",
                table: "report_case");

            migrationBuilder.DropColumn(
                name: "about_kind",
                schema: "admin",
                table: "report_case");
        }
    }
}
