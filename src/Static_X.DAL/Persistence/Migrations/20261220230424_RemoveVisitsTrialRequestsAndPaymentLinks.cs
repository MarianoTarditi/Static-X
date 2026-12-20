using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveVisitsTrialRequestsAndPaymentLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GymTrialRequests");

            migrationBuilder.DropTable(
                name: "ReceptionPaymentLinks");

            migrationBuilder.DropTable(
                name: "ReceptionVisits");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReceptionAttempts_GymId_StudentId_Id",
                table: "ReceptionAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionAttempts_GymId_StudentId",
                table: "ReceptionAttempts",
                columns: new[] { "GymId", "StudentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReceptionAttempts_GymId_StudentId",
                table: "ReceptionAttempts");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReceptionAttempts_GymId_StudentId_Id",
                table: "ReceptionAttempts",
                columns: new[] { "GymId", "StudentId", "Id" });

            migrationBuilder.CreateTable(
                name: "GymTrialRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    GymName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    WhatsApp = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymTrialRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReceptionPaymentLinks",
                columns: table => new
                {
                    AttemptId = table.Column<long>(type: "bigint", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    PaymentId = table.Column<long>(type: "bigint", nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LinkedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionPaymentLinks", x => x.AttemptId);
                    table.ForeignKey(
                        name: "FK_ReceptionPaymentLinks_GymMemberships_LinkedBy_GymId",
                        columns: x => new { x.LinkedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionPaymentLinks_Payments_GymId_StudentId_PaymentId",
                        columns: x => new { x.GymId, x.StudentId, x.PaymentId },
                        principalTable: "Payments",
                        principalColumns: new[] { "GymId", "StudentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionPaymentLinks_ReceptionAttempts_GymId_StudentId_AttemptId",
                        columns: x => new { x.GymId, x.StudentId, x.AttemptId },
                        principalTable: "ReceptionAttempts",
                        principalColumns: new[] { "GymId", "StudentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReceptionVisits",
                columns: table => new
                {
                    OpeningAttemptId = table.Column<long>(type: "bigint", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    ExitedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ExitedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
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
                name: "IX_GymTrialRequests_CreatedAtUtc_Id",
                table: "GymTrialRequests",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionPaymentLinks_GymId_StudentId_AttemptId",
                table: "ReceptionPaymentLinks",
                columns: new[] { "GymId", "StudentId", "AttemptId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionPaymentLinks_GymId_StudentId_PaymentId",
                table: "ReceptionPaymentLinks",
                columns: new[] { "GymId", "StudentId", "PaymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionPaymentLinks_LinkedBy_GymId",
                table: "ReceptionPaymentLinks",
                columns: new[] { "LinkedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionPaymentLinks_PaymentId",
                table: "ReceptionPaymentLinks",
                column: "PaymentId",
                unique: true);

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
    }
}
