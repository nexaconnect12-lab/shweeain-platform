using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Messaging.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MessagingReportSubject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "reporter_id",
                schema: "messaging",
                table: "report",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "subject_id",
                schema: "messaging",
                table: "report",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "subject_kind",
                schema: "messaging",
                table: "report",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "title_en",
                schema: "messaging",
                table: "report",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "title_my",
                schema: "messaging",
                table: "report",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_subject_kind",
                schema: "messaging",
                table: "report",
                sql: "subject_kind IN ('listing', 'wanted_request')");

            // Reports stay unchangeable for the runtime role, except that a deleted reporter is forgotten (ADR-0019).
            migrationBuilder.Sql("""
                UPDATE messaging.report r SET subject_kind = c.subject_kind, subject_id = c.subject_id, title_en = c.title_en, title_my = c.title_my
                FROM messaging.conversation c WHERE c.id = r.conversation_id;
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT UPDATE (reporter_id) ON messaging.report TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE UPDATE (reporter_id) ON messaging.report FROM shweeain_core;
                  END IF;
                END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "ck_report_subject_kind",
                schema: "messaging",
                table: "report");

            migrationBuilder.DropColumn(
                name: "subject_id",
                schema: "messaging",
                table: "report");

            migrationBuilder.DropColumn(
                name: "subject_kind",
                schema: "messaging",
                table: "report");

            migrationBuilder.DropColumn(
                name: "title_en",
                schema: "messaging",
                table: "report");

            migrationBuilder.DropColumn(
                name: "title_my",
                schema: "messaging",
                table: "report");

            migrationBuilder.AlterColumn<Guid>(
                name: "reporter_id",
                schema: "messaging",
                table: "report",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
