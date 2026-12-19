using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Profile.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdvertiserSendLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "code_send_count",
                schema: "profile",
                table: "advertiser_profile",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "code_send_window_started_at",
                schema: "profile",
                table: "advertiser_profile",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_advertiser_profile_code_sends",
                schema: "profile",
                table: "advertiser_profile",
                sql: "code_send_count >= 0 AND (code_send_count = 0 OR code_send_window_started_at IS NOT NULL)");

            // Tables created after InitialProfile get TRUNCATE from the default privileges again (Phase 12 review L9).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    REVOKE TRUNCATE ON ALL TABLES IN SCHEMA profile FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_advertiser_profile_code_sends",
                schema: "profile",
                table: "advertiser_profile");

            migrationBuilder.DropColumn(
                name: "code_send_count",
                schema: "profile",
                table: "advertiser_profile");

            migrationBuilder.DropColumn(
                name: "code_send_window_started_at",
                schema: "profile",
                table: "advertiser_profile");
        }
    }
}
