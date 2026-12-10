using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionPaymentLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReceptionAttempts_GymId_StudentId",
                table: "ReceptionAttempts");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReceptionAttempts_GymId_StudentId_Id",
                table: "ReceptionAttempts",
                columns: new[] { "GymId", "StudentId", "Id" });

            migrationBuilder.CreateTable(
                name: "ReceptionPaymentLinks",
                columns: table => new
                {
                    AttemptId = table.Column<long>(type: "bigint", nullable: false),
                    PaymentId = table.Column<long>(type: "bigint", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    LinkedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceptionPaymentLinks");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReceptionAttempts_GymId_StudentId_Id",
                table: "ReceptionAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionAttempts_GymId_StudentId",
                table: "ReceptionAttempts",
                columns: new[] { "GymId", "StudentId" });
        }
    }
}
