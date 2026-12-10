using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionVisits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReceptionVisits",
                columns: table => new
                {
                    OpeningAttemptId = table.Column<long>(type: "bigint", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    ExitedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ExitedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionVisits", x => x.OpeningAttemptId);
                    table.CheckConstraint("CK_ReceptionVisits_ExitAudit", "([ExitedAt] IS NULL AND [ExitedBy] IS NULL) OR ([ExitedAt] IS NOT NULL AND [ExitedBy] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ReceptionVisits_GymMemberships_ExitedBy_GymId",
                        columns: x => new { x.ExitedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionVisits_ReceptionAttempts_GymId_StudentId_OpeningAttemptId",
                        columns: x => new { x.GymId, x.StudentId, x.OpeningAttemptId },
                        principalTable: "ReceptionAttempts",
                        principalColumns: new[] { "GymId", "StudentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionVisits_ExitedBy_GymId",
                table: "ReceptionVisits",
                columns: new[] { "ExitedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionVisits_GymId_StudentId",
                table: "ReceptionVisits",
                columns: new[] { "GymId", "StudentId" },
                unique: true,
                filter: "[ExitedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionVisits_GymId_StudentId_OpeningAttemptId",
                table: "ReceptionVisits",
                columns: new[] { "GymId", "StudentId", "OpeningAttemptId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceptionVisits");
        }
    }
}
