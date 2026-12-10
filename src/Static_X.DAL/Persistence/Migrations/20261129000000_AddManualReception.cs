using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddManualReception : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReceptionAttempts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionAttempts", x => x.Id);
                    table.CheckConstraint("CK_ReceptionAttempts_Reason",
                        "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage')");
                    table.ForeignKey(
                        name: "FK_ReceptionAttempts_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionAttempts_GymId_StudentId",
                table: "ReceptionAttempts",
                columns: new[] { "GymId", "StudentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [ReceptionAttempts] WITH (TABLOCKX, HOLDLOCK))
                    THROW 51004, 'Reception history requires separately authorized preservation before rollback.', 1;
                """);
            migrationBuilder.DropTable(name: "ReceptionAttempts");
        }
    }
}
