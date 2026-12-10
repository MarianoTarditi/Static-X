using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionGracePeriod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.AddColumn<int>(
                name: "ReceptionGraceDays",
                table: "Gimnasios",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_ReceptionGraceDays",
                table: "Gimnasios",
                sql: "[ReceptionGraceDays] BETWEEN 0 AND 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new System.NotSupportedException("The AddReceptionGracePeriod migration is forward-only.");
    }
}
