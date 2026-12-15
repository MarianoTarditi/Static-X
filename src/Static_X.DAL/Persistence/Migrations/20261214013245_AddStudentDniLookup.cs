using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentDniLookup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DniLookup",
                table: "Alumnos",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Alumnos_GimnasioId_DniLookup",
                table: "Alumnos",
                columns: new[] { "GimnasioId", "DniLookup" },
                unique: true,
                filter: "[DniLookup] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Alumnos_GimnasioId_DniLookup",
                table: "Alumnos");

            migrationBuilder.DropColumn(
                name: "DniLookup",
                table: "Alumnos");
        }
    }
}
