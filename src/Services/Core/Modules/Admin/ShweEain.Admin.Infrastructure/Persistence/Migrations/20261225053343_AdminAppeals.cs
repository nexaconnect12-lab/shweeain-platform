using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdminAppeals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "appeal",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_by = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decision_reason = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    explanation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    recorded_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    closed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_appeal", x => x.id);
                    table.CheckConstraint("ck_appeal_channel", "channel IN ('app', 'email')");
                    table.CheckConstraint("ck_appeal_closed", "(status = 'open') = (closed_at IS NULL) AND (status = 'open') = (closed_by IS NULL)");
                    table.CheckConstraint("ck_appeal_decider", "status NOT IN ('accepted', 'declined') OR (closed_by <> decision_by AND closed_by <> user_id)");
                    table.CheckConstraint("ck_appeal_recorded", "(channel = 'email') = (recorded_by IS NOT NULL)");
                    table.CheckConstraint("ck_appeal_status", "status IN ('open', 'accepted', 'declined', 'closed')");
                    table.CheckConstraint("ck_appeal_subject_kind", "subject_kind IN ('listing', 'wanted_request', 'suspension')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_appeal_closed",
                schema: "admin",
                table: "appeal",
                column: "closed_at",
                filter: "closed_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_appeal_queue",
                schema: "admin",
                table: "appeal",
                columns: new[] { "status", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_appeal_user",
                schema: "admin",
                table: "appeal",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_appeal_decision",
                schema: "admin",
                table: "appeal",
                columns: new[] { "subject_id", "subject_kind", "decision_at" },
                unique: true);

            // Like report cases (ADR-0019): the runtime role cannot delete an appeal; this function, with the owner's
            // rights, erases decided ones, and never within a year of the decision whatever is asked for.
            migrationBuilder.Sql("""
                CREATE FUNCTION admin.erase_closed_appeals(p_closed_before timestamptz) RETURNS integer
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
                DECLARE
                  v_count integer;
                BEGIN
                  DELETE FROM admin.appeal WHERE closed_at < LEAST(p_closed_before, now() - interval '365 days');
                  GET DIAGNOSTICS v_count = ROW_COUNT;
                  RETURN v_count;
                END $$;
                REVOKE ALL ON FUNCTION admin.erase_closed_appeals(timestamptz) FROM PUBLIC;
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT EXECUTE ON FUNCTION admin.erase_closed_appeals(timestamptz) TO shweeain_core;
                    GRANT SELECT, INSERT, UPDATE ON admin.appeal TO shweeain_core;
                    REVOKE DELETE, TRUNCATE ON admin.appeal FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION admin.erase_closed_appeals(timestamptz);");

            migrationBuilder.DropTable(
                name: "appeal",
                schema: "admin");
        }
    }
}
