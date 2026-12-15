using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeReminderSimulations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FeeReminderSimulations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    StudentName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Phase = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    DeliveryStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderSimulations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FeeReminderSimulations_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_BusinessDate_Phase_StudentId",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "BusinessDate", "Phase", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_Id",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_StudentId",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "StudentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FeeReminderSimulations");
        }
    }
}
