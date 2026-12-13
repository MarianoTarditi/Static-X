using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InboxNotifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxNotifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InboxNotifications_CashClosings_GymId_BusinessDate",
                        columns: x => new { x.GymId, x.BusinessDate },
                        principalTable: "CashClosings",
                        principalColumns: new[] { "GymId", "BusinessDate" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InboxNotifications_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_AccountId_GymId",
                table: "InboxNotifications",
                columns: new[] { "AccountId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "BusinessDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_Id",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_Unread",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "Id" },
                filter: "[ReadAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InboxNotifications");
        }
    }
}
