using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Wanted.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Every room request offers the chat in the app (K-211): added to the requests that did not. No event is needed,
    /// because the contacts of a request are not part of its events.
    /// </summary>
    public partial class WantedChatAlwaysOffered : Migration
    {
        public const string AddChat = """
            UPDATE wanted.wanted_ad
            SET contact_channels = array_prepend('in_app_chat', contact_channels)
            WHERE NOT ('in_app_chat' = ANY (contact_channels));
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(AddChat);

        /// <summary>Which requests had no chat is not kept; a request with the chat is valid for the older version too.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
