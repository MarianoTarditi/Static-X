using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SoftDeleteStudentFichas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alumnos_GimnasioId_Email",
                table: "Alumnos");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Alumnos",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alumnos_GimnasioId_Email",
                table: "Alumnos",
                columns: new[] { "GimnasioId", "Email" },
                unique: true,
                filter: "[DeletedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alumnos_GimnasioId_Email",
                table: "Alumnos");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Alumnos");

            migrationBuilder.CreateIndex(
                name: "IX_Alumnos_GimnasioId_Email",
                table: "Alumnos",
                columns: new[] { "GimnasioId", "Email" },
                unique: true);
        }
    }
}
