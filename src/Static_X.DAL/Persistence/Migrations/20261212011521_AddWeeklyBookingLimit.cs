using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeeklyBookingLimit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WeeklyBookingLimit",
                table: "GymPlans",
                type: "int",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_GymPlans_WeeklyBookingLimit",
                table: "GymPlans",
                sql: "[WeeklyBookingLimit] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_GymPlans_WeeklyBookingLimit",
                table: "GymPlans");

            migrationBuilder.DropColumn(
                name: "WeeklyBookingLimit",
                table: "GymPlans");
        }
    }
}
