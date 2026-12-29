using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Listing.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Every ad offers the chat in the app (K-211): added to the ads that did not. No event is needed, because the search
    /// uses only the other contacts of an ad (for the badge).
    /// </summary>
    public partial class ChatAlwaysOffered : Migration
    {
        public const string AddChat = """
            UPDATE listing.listing
            SET contact_channels = array_prepend('in_app_chat', contact_channels)
            WHERE NOT ('in_app_chat' = ANY (contact_channels));
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(AddChat);

        /// <summary>Which ads had no chat is not kept; an ad with the chat is valid for the older version too.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
