using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminInitial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "admin");

            migrationBuilder.CreateTable(
                name: "audit_log",
                schema: "admin",
                columns: table => new
                {
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    actor_roles = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    action = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    target_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    target_id = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    reason = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    previous_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_log", x => x.sequence);
                    table.CheckConstraint("ck_audit_log_hashes", "previous_hash ~ '^[0-9a-f]{64}$' AND hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_audit_log_sequence", "sequence >= 1");
                });

            migrationBuilder.CreateTable(
                name: "report_case",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reported_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_report_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    report_count = table.Column<int>(type: "integer", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    outcome = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_report_case", x => x.id);
                    table.CheckConstraint("ck_report_case_closed", "(status = 'open') = (closed_at IS NULL) AND (status = 'open') = (closed_by IS NULL) AND (status = 'resolved') = (outcome IS NOT NULL)");
                    table.CheckConstraint("ck_report_case_count", "report_count >= 0");
                    table.CheckConstraint("ck_report_case_outcome", "outcome IN ('content_removed', 'account_suspended', 'advertiser_contacted', 'other_action')");
                    table.CheckConstraint("ck_report_case_priority", "priority IN (0, 1)");
                    table.CheckConstraint("ck_report_case_status", "status IN ('open', 'resolved', 'dismissed')");
                    table.CheckConstraint("ck_report_case_subject_kind", "subject_kind IN ('listing', 'wanted_request', 'conversation')");
                });

            migrationBuilder.CreateTable(
                name: "suspension",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    suspended_by = table.Column<Guid>(type: "uuid", nullable: false),
                    suspended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    lifted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    lift_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_suspension", x => x.id);
                    table.CheckConstraint("ck_suspension_lifted", "(lifted_at IS NULL) = (lifted_by IS NULL)");
                    table.CheckConstraint("ck_suspension_reason", "reason IN ('scam', 'spam', 'harassment', 'discrimination', 'fake_listings', 'other')");
                });

            migrationBuilder.CreateTable(
                name: "user_report",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reporter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reported_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    source_report_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_report", x => x.id);
                    table.CheckConstraint("ck_user_report_reason", "reason IN ('scam', 'wrong_information', 'already_rented', 'offensive', 'discriminatory', 'spam', 'harassment', 'other')");
                    table.CheckConstraint("ck_user_report_source", "(subject_kind = 'conversation') = (source_report_id IS NOT NULL)");
                    table.CheckConstraint("ck_user_report_subject_kind", "subject_kind IN ('listing', 'wanted_request', 'conversation')");
                    table.ForeignKey(
                        name: "fk_user_report_case",
                        column: x => x.case_id,
                        principalSchema: "admin",
                        principalTable: "report_case",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_actor",
                schema: "admin",
                table: "audit_log",
                columns: new[] { "actor_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_log_target",
                schema: "admin",
                table: "audit_log",
                columns: new[] { "target_id", "sequence" });

            migrationBuilder.CreateIndex(
                name: "ux_audit_log_hash",
                schema: "admin",
                table: "audit_log",
                column: "hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_report_case_queue",
                schema: "admin",
                table: "report_case",
                columns: new[] { "status", "priority", "opened_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_report_case_reported",
                schema: "admin",
                table: "report_case",
                columns: new[] { "reported_user_id", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ux_report_case_open_subject",
                schema: "admin",
                table: "report_case",
                columns: new[] { "subject_kind", "subject_id", "reported_user_id" },
                unique: true,
                filter: "status = 'open'");

            migrationBuilder.CreateIndex(
                name: "ix_suspension_user",
                schema: "admin",
                table: "suspension",
                columns: new[] { "user_id", "suspended_at" });

            migrationBuilder.CreateIndex(
                name: "ux_suspension_active",
                schema: "admin",
                table: "suspension",
                column: "user_id",
                unique: true,
                filter: "lifted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_user_report_case",
                schema: "admin",
                table: "user_report",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_user_report_reporter",
                schema: "admin",
                table: "user_report",
                columns: new[] { "reporter_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_user_report_reporter_subject",
                schema: "admin",
                table: "user_report",
                columns: new[] { "reporter_id", "subject_kind", "subject_id" });

            migrationBuilder.CreateIndex(
                name: "ux_user_report_source",
                schema: "admin",
                table: "user_report",
                column: "source_report_id",
                unique: true,
                filter: "source_report_id IS NOT NULL");

            // The audit log refuses changes even from its owner; the hash chain shows any change made around this.
            migrationBuilder.Sql("""
                CREATE FUNCTION admin.audit_log_is_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  RAISE EXCEPTION 'admin.audit_log is append-only' USING ERRCODE = 'insufficient_privilege';
                END $$;
                CREATE TRIGGER trg_audit_log_append_only BEFORE UPDATE OR DELETE ON admin.audit_log
                  FOR EACH ROW EXECUTE FUNCTION admin.audit_log_is_append_only();
                CREATE TRIGGER trg_audit_log_no_truncate BEFORE TRUNCATE ON admin.audit_log
                  FOR EACH STATEMENT EXECUTE FUNCTION admin.audit_log_is_append_only();
                """);

            // Runtime grants (01-init.sh leaves schema admin without default privileges on purpose): the audit log is
            // insert and read only; cases, reports and suspensions are never deleted by the application.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT USAGE ON SCHEMA admin TO shweeain_core;
                    GRANT SELECT, INSERT ON admin.audit_log TO shweeain_core;
                    GRANT SELECT, INSERT, UPDATE ON admin.report_case, admin.user_report, admin.suspension TO shweeain_core;
                    REVOKE UPDATE, DELETE, TRUNCATE ON admin.audit_log FROM shweeain_core;
                    REVOKE DELETE, TRUNCATE ON admin.report_case, admin.user_report, admin.suspension FROM shweeain_core;
                    REVOKE ALL ON admin.__ef_migrations_history FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_audit_log_no_truncate ON admin.audit_log; DROP TRIGGER IF EXISTS trg_audit_log_append_only ON admin.audit_log;");

            migrationBuilder.DropTable(
                name: "audit_log",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "suspension",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "user_report",
                schema: "admin");

            migrationBuilder.DropTable(
                name: "report_case",
                schema: "admin");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS admin.audit_log_is_append_only();");
        }
    }
}
