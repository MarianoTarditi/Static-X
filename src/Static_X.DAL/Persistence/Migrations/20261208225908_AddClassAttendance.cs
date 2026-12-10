using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddClassAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClassAttendances",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    Present = table.Column<bool>(type: "bit", nullable: false),
                    MarkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MarkedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassAttendances", x => new { x.GymId, x.ClassId, x.StudentId });
                    table.ForeignKey(
                        name: "FK_ClassAttendances_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendances_GymClassSessions_GymId_ClassId",
                        columns: x => new { x.GymId, x.ClassId },
                        principalTable: "GymClassSessions",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendances_GymMemberships_MarkedBy_GymId",
                        columns: x => new { x.MarkedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendances_GymId_StudentId",
                table: "ClassAttendances",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendances_MarkedBy_GymId",
                table: "ClassAttendances",
                columns: new[] { "MarkedBy", "GymId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("The AddClassAttendance migration is forward-only.");
    }
}
