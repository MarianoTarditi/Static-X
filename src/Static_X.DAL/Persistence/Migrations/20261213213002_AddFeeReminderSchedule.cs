using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeReminderSchedule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<TimeOnly>(
                name: "ScheduledTime",
                table: "FeeReminderSimulations",
                type: "time",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FeeReminderSchedules",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    BeforeEnabled = table.Column<bool>(type: "bit", nullable: false),
                    BeforeTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    DueEnabled = table.Column<bool>(type: "bit", nullable: false),
                    DueTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    OverdueEnabled = table.Column<bool>(type: "bit", nullable: false),
                    OverdueTime = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderSchedules", x => x.GymId);
                    table.ForeignKey(
                        name: "FK_FeeReminderSchedules_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FeeReminderSchedules");

            migrationBuilder.DropColumn(
                name: "ScheduledTime",
                table: "FeeReminderSimulations");
        }
    }
}
