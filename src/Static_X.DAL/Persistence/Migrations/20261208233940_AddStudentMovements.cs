using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentMovementCoverage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentMovementCoverage", x => x.Id);
                    table.CheckConstraint("CK_StudentMovementCoverage_Id", "[Id] = 1");
                });

            migrationBuilder.CreateTable(
                name: "StudentMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentMovements", x => x.Id);
                    table.CheckConstraint("CK_StudentMovements_Kind", "[Kind] IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_StudentMovements_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudentMovements_GymId_BusinessDate",
                table: "StudentMovements",
                columns: new[] { "GymId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentMovements_GymId_StudentId",
                table: "StudentMovements",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.Sql("INSERT INTO [StudentMovementCoverage] ([Id], [StartedAt]) VALUES (1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("The AddStudentMovements migration is forward-only.");
    }
}
