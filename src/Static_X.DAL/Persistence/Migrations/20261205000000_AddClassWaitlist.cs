using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <inheritdoc />
public partial class AddClassWaitlist : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ClassWaitlistEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ClosureReason = table.Column<int>(type: "int", nullable: true),
                EnqueuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                GymId = table.Column<int>(type: "int", nullable: false),
                Sequence = table.Column<long>(type: "bigint", nullable: false),
                StudentId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClassWaitlistEntries", entry => entry.Id);
                table.CheckConstraint("CK_ClassWaitlistEntries_Closure",
                    "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3))");
                table.CheckConstraint("CK_ClassWaitlistEntries_Sequence", "[Sequence] > 0");
                table.ForeignKey("FK_ClassWaitlistEntries_Alumnos_GymId_StudentId", entry => new { entry.GymId, entry.StudentId },
                    "Alumnos", ["GimnasioId", "Id"], onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ClassWaitlistEntries_GymClassSessions_GymId_ClassId", entry => new { entry.GymId, entry.ClassId },
                    "GymClassSessions", ["GymId", "Id"], onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistEntries_GymId_ClassId_ClosedAt_Sequence", table: "ClassWaitlistEntries",
            columns: ["GymId", "ClassId", "ClosedAt", "Sequence"]);
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistEntries_GymId_ClassId_Sequence", table: "ClassWaitlistEntries",
            columns: ["GymId", "ClassId", "Sequence"], unique: true);
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistEntries_GymId_ClassId_StudentId", table: "ClassWaitlistEntries",
            columns: ["GymId", "ClassId", "StudentId"], unique: true, filter: "[ClosedAt] IS NULL");
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistEntries_GymId_StudentId", table: "ClassWaitlistEntries", columns: ["GymId", "StudentId"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassWaitlist migration is forward-only.");
}
