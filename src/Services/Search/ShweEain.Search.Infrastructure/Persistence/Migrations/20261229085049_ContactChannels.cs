using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ContactChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "contact_channels",
                schema: "search",
                table: "room_listing_index",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            migrationBuilder.AddColumn<string[]>(
                name: "verified_channels",
                schema: "search",
                table: "advertiser",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'::text[]");

            // Until now a confirmed e-mail address was enough for "contact verified", so nearly every row says true (K-79).
            // Without channels nothing is known to be confirmed; publish-profile-blocks and the listing events fill them.
            migrationBuilder.Sql("""
                UPDATE search.advertiser SET contact_verified = FALSE WHERE contact_verified;
                UPDATE search.room_listing_index SET contact_verified = FALSE WHERE contact_verified;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "contact_channels",
                schema: "search",
                table: "room_listing_index");

            migrationBuilder.DropColumn(
                name: "verified_channels",
                schema: "search",
                table: "advertiser");
        }
    }
}
