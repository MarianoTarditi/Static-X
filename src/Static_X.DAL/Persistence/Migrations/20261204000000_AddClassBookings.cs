using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <inheritdoc />
public partial class AddClassBookings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(name: "AK_GymClassSessions_GymId_Id", table: "GymClassSessions", columns: ["GymId", "Id"]);

        migrationBuilder.CreateTable(
            name: "ClassBookings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GymId = table.Column<int>(type: "int", nullable: false),
                ReleasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                ReservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                StudentId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClassBookings", booking => booking.Id);
                table.ForeignKey("FK_ClassBookings_Alumnos_GymId_StudentId", booking => new { booking.GymId, booking.StudentId },
                    "Alumnos", ["GimnasioId", "Id"], onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ClassBookings_GymClassSessions_GymId_ClassId", booking => new { booking.GymId, booking.ClassId },
                    "GymClassSessions", ["GymId", "Id"], onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_ClassBookings_GymId_ClassId_StudentId", table: "ClassBookings",
            columns: ["GymId", "ClassId", "StudentId"], unique: true, filter: "[ReleasedAt] IS NULL");
        migrationBuilder.CreateIndex(name: "IX_ClassBookings_GymId_StudentId", table: "ClassBookings", columns: ["GymId", "StudentId"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassBookings migration is forward-only.");
}
