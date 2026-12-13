using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationPreferencesAndPaymentVoids : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "BusinessDate",
                table: "InboxNotifications",
                type: "date",
                nullable: true,
                oldClrType: typeof(DateOnly),
                oldType: "date");

            migrationBuilder.AddColumn<long>(
                name: "PaymentId",
                table: "InboxNotifications",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StudentId",
                table: "InboxNotifications",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NotificationPreferences",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CashClosingDiscrepancy = table.Column<bool>(type: "bit", nullable: false),
                    PaymentVoided = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationPreferences", x => new { x.AccountId, x.GymId })
                        .Annotation("SqlServer:Clustered", false);
                    table.ForeignKey(
                        name: "FK_NotificationPreferences_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "BusinessDate" },
                unique: true,
                filter: "[BusinessDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_PaymentId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "PaymentId" },
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_StudentId_PaymentId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "StudentId", "PaymentId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications",
                sql: "([BusinessDate] IS NOT NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL) OR ([BusinessDate] IS NULL AND [StudentId] IS NOT NULL AND [PaymentId] IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_InboxNotifications_Payments_GymId_StudentId_PaymentId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "StudentId", "PaymentId" },
                principalTable: "Payments",
                principalColumns: new[] { "GymId", "StudentId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [InboxNotifications] WHERE [PaymentId] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [NotificationPreferences])
                    THROW 51000, 'Cannot roll back populated notification preferences or payment notices.', 1;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_InboxNotifications_Payments_GymId_StudentId_PaymentId",
                table: "InboxNotifications");

            migrationBuilder.DropTable(
                name: "NotificationPreferences");

            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications");

            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_AccountId_PaymentId",
                table: "InboxNotifications");

            migrationBuilder.DropIndex(
                name: "IX_InboxNotifications_GymId_StudentId_PaymentId",
                table: "InboxNotifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotifications_Source",
                table: "InboxNotifications");

            migrationBuilder.DropColumn(
                name: "PaymentId",
                table: "InboxNotifications");

            migrationBuilder.DropColumn(
                name: "StudentId",
                table: "InboxNotifications");

            migrationBuilder.AlterColumn<DateOnly>(
                name: "BusinessDate",
                table: "InboxNotifications",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                oldClrType: typeof(DateOnly),
                oldType: "date",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "BusinessDate" },
                unique: true);
        }
    }
}
