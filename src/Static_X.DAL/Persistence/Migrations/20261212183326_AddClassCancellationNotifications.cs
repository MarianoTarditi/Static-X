using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClassCancellationNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications");

            migrationBuilder.AddColumn<bool>(
                name: "ClassCancelled",
                table: "NotificationPreferences",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClassCancelledAt",
                table: "InboxNotifications",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ClassId",
                table: "InboxNotifications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReleasedBookings",
                table: "InboxNotifications",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_ClassId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "ClassId" },
                unique: true,
                filter: "[ClassId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_ClassId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "ClassId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications",
                sql: "([ClassId] IS NULL AND [ClassCancelledAt] IS NULL AND [ReleasedBookings] IS NULL AND (([BusinessDate] IS NOT NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL) OR ([BusinessDate] IS NULL AND [StudentId] IS NOT NULL AND [PaymentId] IS NOT NULL))) OR ([ClassId] IS NOT NULL AND [ClassCancelledAt] IS NOT NULL AND [ReleasedBookings] IS NOT NULL AND [ReleasedBookings] >= 0 AND [BusinessDate] IS NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_InboxNotifications_GymClassSessions_GymId_ClassId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "ClassId" },
                principalTable: "GymClassSessions",
                principalColumns: new[] { "GymId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [InboxNotifications] WHERE [ClassId] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [NotificationPreferences] WHERE [ClassCancelled] = 0)
                    THROW 51000, 'Cannot roll back populated class cancellation notices or preferences.', 1;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_InboxNotifications_GymClassSessions_GymId_ClassId",
                table: "InboxNotifications");

            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_AccountId_ClassId",
                table: "InboxNotifications");

            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_ClassId",
                table: "InboxNotifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications");

            migrationBuilder.DropColumn(
                name: "ClassCancelled",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "ClassCancelledAt",
                table: "InboxNotifications");

            migrationBuilder.DropColumn(
                name: "ClassId",
                table: "InboxNotifications");

            migrationBuilder.DropColumn(
                name: "ReleasedBookings",
                table: "InboxNotifications");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications",
                sql: "([BusinessDate] IS NOT NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL) OR ([BusinessDate] IS NULL AND [StudentId] IS NOT NULL AND [PaymentId] IS NOT NULL)");
        }
    }
}
