using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ad_rules",
                schema: "admin",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    changed_by = table.Column<Guid>(type: "uuid", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    listing_max_drafts = table.Column<int>(type: "integer", nullable: false),
                    listing_max_photos = table.Column<int>(type: "integer", nullable: false),
                    listing_reminder_days = table.Column<int>(type: "integer", nullable: false),
                    listing_repost_hours = table.Column<int>(type: "integer", nullable: false),
                    listing_review = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    listing_review_first = table.Column<bool>(type: "boolean", nullable: false),
                    listing_validity_days = table.Column<int>(type: "integer", nullable: false),
                    wanted_max_open_ads = table.Column<int>(type: "integer", nullable: false),
                    wanted_repost_hours = table.Column<int>(type: "integer", nullable: false),
                    wanted_review = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wanted_validity_days = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ad_rules", x => x.id);
                    table.CheckConstraint("ck_ad_rules_range", "listing_validity_days >= 7 AND listing_validity_days <= 90 AND listing_repost_hours >= 1 AND listing_repost_hours <= 168 AND listing_reminder_days >= 0 AND listing_reminder_days <= 14 AND listing_reminder_days < listing_validity_days AND listing_max_drafts >= 1 AND listing_max_drafts <= 50 AND listing_max_photos >= 1 AND listing_max_photos <= 30 AND wanted_validity_days >= 7 AND wanted_validity_days <= 90 AND wanted_repost_hours >= 1 AND wanted_repost_hours <= 168 AND wanted_max_open_ads >= 1 AND wanted_max_open_ads <= 20");
                    table.CheckConstraint("ck_ad_rules_review", "listing_review IN ('flagged', 'all') AND wanted_review IN ('flagged', 'all')");
                });

            // Append-only, like the audit log: the runtime role adds and reads versions, it never rewrites one.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'shweeain_core') THEN
                    GRANT SELECT, INSERT ON admin.ad_rules TO shweeain_core;
                    REVOKE UPDATE, DELETE, TRUNCATE ON admin.ad_rules FROM shweeain_core;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ad_rules",
                schema: "admin");
        }
    }
}
