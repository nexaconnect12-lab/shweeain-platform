using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShweEain.Profile.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProfileTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "terms_accepted_at",
                schema: "profile",
                table: "user_profile",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "terms_version",
                schema: "profile",
                table: "user_profile",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_profile_terms",
                schema: "profile",
                table: "user_profile",
                sql: "(terms_version IS NULL) = (terms_accepted_at IS NULL) AND terms_version > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_profile_terms",
                schema: "profile",
                table: "user_profile");

            migrationBuilder.DropColumn(
                name: "terms_accepted_at",
                schema: "profile",
                table: "user_profile");

            migrationBuilder.DropColumn(
                name: "terms_version",
                schema: "profile",
                table: "user_profile");
        }
    }
}
