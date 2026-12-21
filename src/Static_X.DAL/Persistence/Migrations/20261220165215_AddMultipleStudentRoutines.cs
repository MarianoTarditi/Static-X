using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <summary>
    /// Allows several named routines per student. Every existing routine keeps its content, revision and progress:
    /// it receives an identity ID, its days, exercises and completion marks are relinked to that ID, and a missing
    /// or blank title becomes the required name «Rutina». Down refuses to run while any student has more than one
    /// routine; otherwise it restores the one-routine-per-student keys (names stay as stored, «Rutina» included).
    /// </summary>
    public partial class AddMultipleStudentRoutines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_StudentRoutineExercises_StudentRoutineDays_StudentId_DayPosition", table: "StudentRoutineExercises");
            migrationBuilder.DropForeignKey(name: "FK_StudentRoutineDays_StudentRoutines_StudentId", table: "StudentRoutineDays");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutineExercises", table: "StudentRoutineExercises");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutineDays", table: "StudentRoutineDays");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutines", table: "StudentRoutines");

            migrationBuilder.RenameColumn(name: "Title", table: "StudentRoutines", newName: "Name");
            migrationBuilder.AddColumn<int>(name: "Id", table: "StudentRoutines", type: "int", nullable: false)
                .Annotation("SqlServer:Identity", "1, 1");
            migrationBuilder.AddColumn<int>(name: "RoutineId", table: "StudentRoutineDays", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "RoutineId", table: "StudentRoutineExercises", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "RoutineId", table: "StudentExerciseCompletions", type: "int", nullable: false, defaultValue: 0);

            // Each student had at most one routine, so StudentId identifies the owning routine deterministically.
            migrationBuilder.Sql("""
                UPDATE [StudentRoutines] SET [Name] = N'Rutina' WHERE [Name] IS NULL OR LTRIM(RTRIM([Name])) = N'';
                UPDATE d SET d.[RoutineId] = r.[Id] FROM [StudentRoutineDays] d INNER JOIN [StudentRoutines] r ON r.[StudentId] = d.[StudentId];
                UPDATE e SET e.[RoutineId] = r.[Id] FROM [StudentRoutineExercises] e INNER JOIN [StudentRoutines] r ON r.[StudentId] = e.[StudentId];
                UPDATE c SET c.[RoutineId] = r.[Id] FROM [StudentExerciseCompletions] c INNER JOIN [StudentRoutines] r ON r.[StudentId] = c.[StudentId];
                IF EXISTS (SELECT 1 FROM [StudentExerciseCompletions] WHERE [RoutineId] = 0)
                    THROW 51000, 'Completion marks without a routine cannot be relinked.', 1;
                """);

            migrationBuilder.AlterColumn<string>(name: "Name", table: "StudentRoutines", type: "nvarchar(200)", maxLength: 200, nullable: false,
                oldClrType: typeof(string), oldType: "nvarchar(200)", oldMaxLength: 200, oldNullable: true);
            migrationBuilder.DropColumn(name: "StudentId", table: "StudentRoutineExercises");
            migrationBuilder.DropColumn(name: "StudentId", table: "StudentRoutineDays");

            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutines", table: "StudentRoutines", column: "Id");
            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutineDays", table: "StudentRoutineDays", columns: new[] { "RoutineId", "Position" });
            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutineExercises", table: "StudentRoutineExercises", columns: new[] { "RoutineId", "DayPosition", "Position" });
            migrationBuilder.CreateIndex(name: "IX_StudentRoutines_StudentId_Name", table: "StudentRoutines", columns: new[] { "StudentId", "Name" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_StudentExerciseCompletions_RoutineId", table: "StudentExerciseCompletions", column: "RoutineId");

            migrationBuilder.AddForeignKey(name: "FK_StudentRoutineDays_StudentRoutines_RoutineId", table: "StudentRoutineDays", column: "RoutineId",
                principalTable: "StudentRoutines", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(name: "FK_StudentRoutineExercises_StudentRoutineDays_RoutineId_DayPosition", table: "StudentRoutineExercises",
                columns: new[] { "RoutineId", "DayPosition" }, principalTable: "StudentRoutineDays", principalColumns: new[] { "RoutineId", "Position" },
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(name: "FK_StudentExerciseCompletions_StudentRoutines_RoutineId", table: "StudentExerciseCompletions", column: "RoutineId",
                principalTable: "StudentRoutines", principalColumn: "Id", onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Refuse instead of discarding routines: one-routine-per-student keys cannot hold several.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [StudentRoutines] GROUP BY [StudentId] HAVING COUNT(*) > 1)
                    THROW 51001, 'Students with more than one routine prevent reverting AddMultipleStudentRoutines.', 1;
                """);

            migrationBuilder.DropForeignKey(name: "FK_StudentExerciseCompletions_StudentRoutines_RoutineId", table: "StudentExerciseCompletions");
            migrationBuilder.DropForeignKey(name: "FK_StudentRoutineExercises_StudentRoutineDays_RoutineId_DayPosition", table: "StudentRoutineExercises");
            migrationBuilder.DropForeignKey(name: "FK_StudentRoutineDays_StudentRoutines_RoutineId", table: "StudentRoutineDays");
            migrationBuilder.DropIndex(name: "IX_StudentExerciseCompletions_RoutineId", table: "StudentExerciseCompletions");
            migrationBuilder.DropIndex(name: "IX_StudentRoutines_StudentId_Name", table: "StudentRoutines");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutineExercises", table: "StudentRoutineExercises");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutineDays", table: "StudentRoutineDays");
            migrationBuilder.DropPrimaryKey(name: "PK_StudentRoutines", table: "StudentRoutines");

            migrationBuilder.AddColumn<int>(name: "StudentId", table: "StudentRoutineDays", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "StudentId", table: "StudentRoutineExercises", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.Sql("""
                UPDATE d SET d.[StudentId] = r.[StudentId] FROM [StudentRoutineDays] d INNER JOIN [StudentRoutines] r ON r.[Id] = d.[RoutineId];
                UPDATE e SET e.[StudentId] = r.[StudentId] FROM [StudentRoutineExercises] e INNER JOIN [StudentRoutines] r ON r.[Id] = e.[RoutineId];
                """);

            migrationBuilder.DropColumn(name: "RoutineId", table: "StudentExerciseCompletions");
            migrationBuilder.DropColumn(name: "RoutineId", table: "StudentRoutineExercises");
            migrationBuilder.DropColumn(name: "RoutineId", table: "StudentRoutineDays");
            migrationBuilder.DropColumn(name: "Id", table: "StudentRoutines");
            migrationBuilder.AlterColumn<string>(name: "Name", table: "StudentRoutines", type: "nvarchar(200)", maxLength: 200, nullable: true,
                oldClrType: typeof(string), oldType: "nvarchar(200)", oldMaxLength: 200);
            migrationBuilder.RenameColumn(name: "Name", table: "StudentRoutines", newName: "Title");

            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutines", table: "StudentRoutines", column: "StudentId");
            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutineDays", table: "StudentRoutineDays", columns: new[] { "StudentId", "Position" });
            migrationBuilder.AddPrimaryKey(name: "PK_StudentRoutineExercises", table: "StudentRoutineExercises", columns: new[] { "StudentId", "DayPosition", "Position" });
            migrationBuilder.AddForeignKey(name: "FK_StudentRoutineDays_StudentRoutines_StudentId", table: "StudentRoutineDays", column: "StudentId",
                principalTable: "StudentRoutines", principalColumn: "StudentId", onDelete: ReferentialAction.Cascade);
            migrationBuilder.AddForeignKey(name: "FK_StudentRoutineExercises_StudentRoutineDays_StudentId_DayPosition", table: "StudentRoutineExercises",
                columns: new[] { "StudentId", "DayPosition" }, principalTable: "StudentRoutineDays", principalColumns: new[] { "StudentId", "Position" },
                onDelete: ReferentialAction.Cascade);
        }
    }
}
