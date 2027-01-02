using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Admin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AdRuleDays : Migration
    {
        private const string Before = "listing_validity_days >= 7 AND listing_validity_days <= 90 AND listing_repost_hours >= 1 AND listing_repost_hours <= 168 AND listing_reminder_days >= 0 AND listing_reminder_days <= 14 AND listing_reminder_days < listing_validity_days AND listing_max_drafts >= 1 AND listing_max_drafts <= 50 AND listing_max_photos >= 1 AND listing_max_photos <= 30 AND wanted_validity_days >= 7 AND wanted_validity_days <= 90 AND wanted_repost_hours >= 1 AND wanted_repost_hours <= 168 AND wanted_max_open_ads >= 1 AND wanted_max_open_ads <= 20";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The defaults are the configured values until now: rules saved before mean them, and so does a service still running during the update.
            migrationBuilder.AddColumn<int>(name: "listing_answer_days", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 7);
            migrationBuilder.AddColumn<int>(name: "listing_check_days", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 14);
            migrationBuilder.AddColumn<int>(name: "listing_days_after_move_in", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 7);
            migrationBuilder.AddColumn<int>(name: "listing_max_validity_days", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 90);
            migrationBuilder.AddColumn<int>(name: "wanted_days_after_move_in", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 7);
            migrationBuilder.AddColumn<int>(name: "wanted_max_validity_days", schema: "admin", table: "ad_rules", type: "integer", nullable: false, defaultValue: 90);
            migrationBuilder.DropCheckConstraint(name: "ck_ad_rules_range", schema: "admin", table: "ad_rules");
            migrationBuilder.AddCheckConstraint(name: "ck_ad_rules_range", schema: "admin", table: "ad_rules", sql: Before + " AND listing_days_after_move_in >= 0 AND listing_days_after_move_in <= 30 AND wanted_days_after_move_in >= 0 AND wanted_days_after_move_in <= 30 AND listing_max_validity_days >= 7 AND listing_max_validity_days <= 180 AND listing_max_validity_days >= listing_validity_days AND wanted_max_validity_days >= 7 AND wanted_max_validity_days <= 180 AND wanted_max_validity_days >= wanted_validity_days AND listing_check_days >= 0 AND listing_check_days <= 60 AND listing_answer_days >= 1 AND listing_answer_days <= 30");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "ck_ad_rules_range", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "listing_answer_days", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "listing_check_days", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "listing_days_after_move_in", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "listing_max_validity_days", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "wanted_days_after_move_in", schema: "admin", table: "ad_rules");
            migrationBuilder.DropColumn(name: "wanted_max_validity_days", schema: "admin", table: "ad_rules");
            migrationBuilder.AddCheckConstraint(name: "ck_ad_rules_range", schema: "admin", table: "ad_rules", sql: Before);
        }
    }
}
