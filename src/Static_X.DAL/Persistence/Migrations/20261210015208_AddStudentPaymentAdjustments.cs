using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentPaymentAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments");

            migrationBuilder.AddColumn<long>(
                name: "CashDiscountCents",
                table: "Payments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "EnrollmentFeeCents",
                table: "Payments",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "StudentCashDiscountBasisPoints",
                table: "Gimnasios",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "StudentEnrollmentFeeCents",
                table: "Gimnasios",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Adjustments",
                table: "Payments",
                sql: "[EnrollmentFeeCents] BETWEEN 0 AND 10000000000 AND [CashDiscountCents] >= 0 AND [AmountCents] > [EnrollmentFeeCents] AND [AmountCents] - [EnrollmentFeeCents] + [CashDiscountCents] <= 10000000000 AND ([Method] = 1 OR [CashDiscountCents] = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments",
                sql: "[AmountCents] > 0 AND [AmountCents] <= 20000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_StudentPaymentAdjustments",
                table: "Gimnasios",
                sql: "[StudentEnrollmentFeeCents] BETWEEN 0 AND 10000000000 AND [StudentCashDiscountBasisPoints] BETWEEN 0 AND 9999");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [Payments] WITH (TABLOCKX, HOLDLOCK) WHERE [EnrollmentFeeCents] <> 0 OR [CashDiscountCents] <> 0) THROW 51000, 'Payment adjustment rollback requires an approved archival operation.', 1;");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Adjustments",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Gimnasios_StudentPaymentAdjustments",
                table: "Gimnasios");

            migrationBuilder.DropColumn(
                name: "CashDiscountCents",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "EnrollmentFeeCents",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "StudentCashDiscountBasisPoints",
                table: "Gimnasios");

            migrationBuilder.DropColumn(
                name: "StudentEnrollmentFeeCents",
                table: "Gimnasios");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments",
                sql: "[AmountCents] > 0 AND [AmountCents] <= 10000000000");
        }
    }
}
