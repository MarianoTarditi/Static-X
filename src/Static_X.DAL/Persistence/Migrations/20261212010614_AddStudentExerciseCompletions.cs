using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentExerciseCompletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentExerciseCompletions",
                columns: table => new
                {
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    RoutineRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DayPosition = table.Column<int>(type: "int", nullable: false),
                    ExercisePosition = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentExerciseCompletions", x => new { x.StudentId, x.RoutineRevision, x.BusinessDate, x.DayPosition, x.ExercisePosition });
                    table.ForeignKey(
                        name: "FK_StudentExerciseCompletions_Alumnos_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Alumnos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentExerciseCompletions");
        }
    }
}
