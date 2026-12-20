using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveNotificationsAndVideos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentRoutineExercises_LibraryVideos_VideoId",
                table: "StudentRoutineExercises");

            migrationBuilder.DropTable(
                name: "InboxNotifications");

            migrationBuilder.DropTable(
                name: "LibraryVideos");

            migrationBuilder.DropTable(
                name: "NotificationPreferences");

            migrationBuilder.DropTable(
                name: "VideoObjects");

            migrationBuilder.DropIndex(
                name: "IX_StudentRoutineExercises_VideoId",
                table: "StudentRoutineExercises");

            migrationBuilder.DropColumn(
                name: "VideoId",
                table: "StudentRoutineExercises");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VideoId",
                table: "StudentRoutineExercises",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InboxNotifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StudentId = table.Column<int>(type: "int", nullable: true),
                    PaymentId = table.Column<long>(type: "bigint", nullable: true),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ClassCancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReleasedBookings = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxNotifications", x => x.Id);
                    table.CheckConstraint("CK_InboxNotifications_Source", "([ClassId] IS NULL AND [ClassCancelledAt] IS NULL AND [ReleasedBookings] IS NULL AND (([BusinessDate] IS NOT NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL) OR ([BusinessDate] IS NULL AND [StudentId] IS NOT NULL AND [PaymentId] IS NOT NULL))) OR ([ClassId] IS NOT NULL AND [ClassCancelledAt] IS NOT NULL AND [ReleasedBookings] IS NOT NULL AND [ReleasedBookings] >= 0 AND [BusinessDate] IS NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_InboxNotifications_CashClosings_GymId_BusinessDate",
                        columns: x => new { x.GymId, x.BusinessDate },
                        principalTable: "CashClosings",
                        principalColumns: new[] { "GymId", "BusinessDate" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InboxNotifications_GymClassSessions_GymId_ClassId",
                        columns: x => new { x.GymId, x.ClassId },
                        principalTable: "GymClassSessions",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InboxNotifications_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InboxNotifications_Payments_GymId_StudentId_PaymentId",
                        columns: x => new { x.GymId, x.StudentId, x.PaymentId },
                        principalTable: "Payments",
                        principalColumns: new[] { "GymId", "StudentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NotificationPreferences",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    CashClosingDiscrepancy = table.Column<bool>(type: "bit", nullable: false),
                    ClassCancelled = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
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

            migrationBuilder.CreateTable(
                name: "VideoObjects",
                columns: table => new
                {
                    Key = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PendingUntil = table.Column<DateTime>(type: "datetime2", nullable: false),
                    State = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VideoObjects", x => x.Key);
                    table.CheckConstraint("CK_VideoObjects_State", "[State] IN ('Pending', 'Active', 'Cleanup')");
                    table.ForeignKey(
                        name: "FK_VideoObjects_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LibraryVideos",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    ObjectKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LibraryVideos", x => x.Id);
                    table.CheckConstraint("CK_LibraryVideos_Category", "[Category] IN ('informational', 'exercise')");
                    table.CheckConstraint("CK_LibraryVideos_Length", "[Length] > 0 AND [Length] <= 100000000");
                    table.ForeignKey(
                        name: "FK_LibraryVideos_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LibraryVideos_VideoObjects_ObjectKey",
                        column: x => x.ObjectKey,
                        principalTable: "VideoObjects",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentRoutineExercises_VideoId",
                table: "StudentRoutineExercises",
                column: "VideoId");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_AccountId_GymId",
                table: "InboxNotifications",
                columns: new[] { "AccountId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "BusinessDate" },
                unique: true,
                filter: "[BusinessDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_ClassId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "ClassId" },
                unique: true,
                filter: "[ClassId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_Id",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_AccountId_PaymentId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "PaymentId" },
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_BusinessDate",
                table: "InboxNotifications",
                columns: new[] { "GymId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_ClassId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "ClassId" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_GymId_StudentId_PaymentId",
                table: "InboxNotifications",
                columns: new[] { "GymId", "StudentId", "PaymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotifications_Unread",
                table: "InboxNotifications",
                columns: new[] { "GymId", "AccountId", "Id" },
                filter: "[ReadAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LibraryVideos_GymId_CreatedAt_Id",
                table: "LibraryVideos",
                columns: new[] { "GymId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LibraryVideos_ObjectKey",
                table: "LibraryVideos",
                column: "ObjectKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VideoObjects_GymId",
                table: "VideoObjects",
                column: "GymId");

            migrationBuilder.CreateIndex(
                name: "IX_VideoObjects_State_NextAttemptAt",
                table: "VideoObjects",
                columns: new[] { "State", "NextAttemptAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_StudentRoutineExercises_LibraryVideos_VideoId",
                table: "StudentRoutineExercises",
                column: "VideoId",
                principalTable: "LibraryVideos",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
