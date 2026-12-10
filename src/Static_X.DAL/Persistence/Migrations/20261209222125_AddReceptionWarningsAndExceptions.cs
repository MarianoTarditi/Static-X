using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionWarningsAndExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.AddColumn<int>(
                name: "ReceptionWarningDays",
                table: "Gimnasios",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_ReceptionWarningDays",
                table: "Gimnasios",
                sql: "[ReceptionWarningDays] BETWEEN 0 AND 3");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new System.NotSupportedException("The AddReceptionWarningsAndExceptions migration is forward-only.");
    }
}
