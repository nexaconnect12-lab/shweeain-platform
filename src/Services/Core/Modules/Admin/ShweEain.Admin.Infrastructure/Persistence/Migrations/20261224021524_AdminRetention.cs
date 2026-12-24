using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "account_deleted_at",
                schema: "admin",
                table: "suspension",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "blocked_identity",
                schema: "admin",
                columns: table => new
                {
                    email_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocked_identity", x => x.email_hash);
                    table.CheckConstraint("ck_blocked_identity_hash", "email_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_blocked_identity_reason", "reason IN ('scam', 'spam', 'harassment', 'discrimination', 'fake_listings', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "screened_account",
                schema: "admin",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    screened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_screened_account", x => x.user_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_report_case_closed",
                schema: "admin",
                table: "report_case",
                column: "closed_at",
                filter: "closed_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_report_case_subject",
                schema: "admin",
                table: "report_case",
                columns: new[] { "subject_id", "subject_kind" });

            // Retention (ADR-0019). The runtime role cannot delete cases, reports or suspensions; these functions, with
            // the owner's rights, erase closed ones, and never within a year of their end whatever is asked for.
            migrationBuilder.Sql("""
                CREATE FUNCTION admin.erase_closed_cases(p_ids uuid[], p_closed_before timestamptz) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                  v_ids uuid[];
                BEGIN
                  SELECT array_agg(c.id) INTO v_ids
                  FROM (SELECT id FROM admin.report_case
                        WHERE id = ANY(p_ids) AND status <> 'open' AND closed_at < LEAST(p_closed_before, now() - interval '365 days')
                        ORDER BY id FOR UPDATE) c;
                  IF v_ids IS NULL THEN
                    RETURN 0;
                  END IF;
                  DELETE FROM admin.user_report WHERE case_id = ANY(v_ids);
                  DELETE FROM admin.report_case WHERE id = ANY(v_ids);
                  RETURN cardinality(v_ids);
                END $$;
                CREATE FUNCTION admin.erase_ended_suspensions(p_ended_before timestamptz) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                  v_count integer;
                BEGIN
                  DELETE FROM admin.suspension
                  WHERE COALESCE(lifted_at, account_deleted_at) < LEAST(p_ended_before, now() - interval '365 days');
                  GET DIAGNOSTICS v_count = ROW_COUNT;
                  RETURN v_count;
                END $$;
                REVOKE ALL ON FUNCTION admin.erase_closed_cases(uuid[], timestamptz), admin.erase_ended_suspensions(timestamptz) FROM PUBLIC;
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT EXECUTE ON FUNCTION admin.erase_closed_cases(uuid[], timestamptz), admin.erase_ended_suspensions(timestamptz) TO shweeain_core;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON admin.blocked_identity, admin.screened_account TO shweeain_core;
                    REVOKE TRUNCATE ON admin.blocked_identity, admin.screened_account FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION admin.erase_closed_cases(uuid[], timestamptz); DROP FUNCTION admin.erase_ended_suspensions(timestamptz);");

            migrationBuilder.DropTable(
                name: "blocked_identity",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "screened_account",
                schema: "admin");

            migrationBuilder.DropIndex(
                name: "ix_report_case_closed",
                schema: "admin",
                table: "report_case");

            migrationBuilder.DropIndex(
                name: "ix_report_case_subject",
                schema: "admin",
                table: "report_case");

            migrationBuilder.DropColumn(
                name: "account_deleted_at",
                schema: "admin",
                table: "suspension");
        }
    }
}
