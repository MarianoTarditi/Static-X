using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <inheritdoc />
public partial class AddClassWaitlistHolds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ClassWaitlistEntries_Closure", table: "ClassWaitlistEntries");
        migrationBuilder.AddUniqueConstraint(
            name: "AK_ClassWaitlistEntries_GymId_ClassId_StudentId_Id", table: "ClassWaitlistEntries",
            columns: ["GymId", "ClassId", "StudentId", "Id"]);
        migrationBuilder.AddCheckConstraint(
            name: "CK_ClassWaitlistEntries_Closure", table: "ClassWaitlistEntries",
            sql: "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4, 5, 6))");

        migrationBuilder.CreateTable(
            name: "ClassWaitlistHolds",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ClosureReason = table.Column<int>(type: "int", nullable: true),
                EntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                GymId = table.Column<int>(type: "int", nullable: false),
                IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                StudentId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClassWaitlistHolds", hold => hold.Id);
                table.CheckConstraint("CK_ClassWaitlistHolds_Closure",
                    "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosedAt] >= [IssuedAt] AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4))");
                table.CheckConstraint("CK_ClassWaitlistHolds_Duration", "[ExpiresAt] > [IssuedAt]");
                table.ForeignKey(
                    name: "FK_ClassWaitlistHolds_ClassWaitlistEntries_GymId_ClassId_StudentId_EntryId",
                    columns: hold => new { hold.GymId, hold.ClassId, hold.StudentId, hold.EntryId },
                    principalTable: "ClassWaitlistEntries",
                    principalColumns: ["GymId", "ClassId", "StudentId", "Id"], onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistHolds_EntryId", table: "ClassWaitlistHolds",
            column: "EntryId", unique: true, filter: "[ClosedAt] IS NULL");
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistHolds_GymId_ClassId_StudentId", table: "ClassWaitlistHolds",
            columns: ["GymId", "ClassId", "StudentId"], unique: true, filter: "[ClosedAt] IS NULL");
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistHolds_GymId_ExpiresAt_Id", table: "ClassWaitlistHolds",
            columns: ["GymId", "ExpiresAt", "Id"], filter: "[ClosedAt] IS NULL");
        migrationBuilder.CreateIndex(name: "IX_ClassWaitlistHolds_GymId_ClassId_StudentId_EntryId", table: "ClassWaitlistHolds",
            columns: ["GymId", "ClassId", "StudentId", "EntryId"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassWaitlistHolds migration is forward-only.");
}
