using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AppErrors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_error",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    platform = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    build = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    page = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    trace = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    count = table.Column<long>(type: "bigint", nullable: false),
                    first_seen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_app_error", x => x.id);
                    table.CheckConstraint("ck_app_error_count", "count >= 1 AND build >= 1");
                    table.CheckConstraint("ck_app_error_platform", "platform IN ('android', 'ios')");
                });

            migrationBuilder.CreateIndex(name: "ux_app_error_fingerprint", schema: "admin", table: "app_error", column: "fingerprint", unique: true);
            migrationBuilder.CreateIndex(name: "ix_app_error_first_seen", schema: "admin", table: "app_error", column: "first_seen");
            migrationBuilder.CreateIndex(name: "ix_app_error_last_seen", schema: "admin", table: "app_error", column: "last_seen");

            // The runtime role counts an error again and erases old ones; what was reported never changes.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE UPDATE, TRUNCATE ON admin.app_error FROM shweeain_core;
                    GRANT SELECT, INSERT, DELETE ON admin.app_error TO shweeain_core;
                    GRANT UPDATE (count, last_seen) ON admin.app_error TO shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.DropTable(name: "app_error", schema: "admin");
    }
}
