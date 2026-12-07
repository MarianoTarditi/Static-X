using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddClassWaitlistNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_ClassWaitlistHolds_GymId_Id",
                table: "ClassWaitlistHolds",
                columns: new[] { "GymId", "Id" });

            migrationBuilder.CreateTable(
                name: "ClassWaitlistNotices",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassWaitlistNotices", x => new { x.GymId, x.OfferId });
                    table.CheckConstraint("CK_ClassWaitlistNotices_Attempts", "[Attempts] >= 0 AND [Attempts] <= 3");
                    table.CheckConstraint("CK_ClassWaitlistNotices_State", "([State] = 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR ([State] = 1 AND [Attempts] > 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseExpiresAt] > [CreatedAt]) OR ([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL)");
                    table.CheckConstraint("CK_ClassWaitlistNotices_Time", "[NextAttemptAt] >= [CreatedAt]");
                    table.ForeignKey(
                        name: "FK_ClassWaitlistNotices_ClassWaitlistHolds_GymId_OfferId",
                        columns: x => new { x.GymId, x.OfferId },
                        principalTable: "ClassWaitlistHolds",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistNotices_GymId_State_NextAttemptAt_OfferId",
                table: "ClassWaitlistNotices",
                columns: new[] { "GymId", "State", "NextAttemptAt", "OfferId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("The AddClassWaitlistNotices migration is forward-only.");
    }
}
