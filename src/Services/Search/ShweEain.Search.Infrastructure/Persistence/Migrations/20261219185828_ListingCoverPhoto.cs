using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Search.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ListingCoverPhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "cover_photo_id",
                schema: "search",
                table: "room_listing_index",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "cover_photo_id",
                schema: "search",
                table: "room_listing_index");
        }
    }
}
