using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeReminderVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChallengeDigest",
                table: "FeeReminderConsents",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChallengeExpiresAt",
                table: "FeeReminderConsents",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderDigest",
                table: "FeeReminderConsents",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VerifiedAt",
                table: "FeeReminderConsents",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderConsents_GymId_ChallengeDigest",
                table: "FeeReminderConsents",
                columns: new[] { "GymId", "ChallengeDigest" },
                unique: true,
                filter: "[ChallengeDigest] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FeeReminderConsents_GymId_ChallengeDigest",
                table: "FeeReminderConsents");

            migrationBuilder.DropColumn(
                name: "ChallengeDigest",
                table: "FeeReminderConsents");

            migrationBuilder.DropColumn(
                name: "ChallengeExpiresAt",
                table: "FeeReminderConsents");

            migrationBuilder.DropColumn(
                name: "SenderDigest",
                table: "FeeReminderConsents");

            migrationBuilder.DropColumn(
                name: "VerifiedAt",
                table: "FeeReminderConsents");
        }
    }
}
