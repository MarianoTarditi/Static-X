using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddCashClosings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CashClosings",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RequestKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpectedCashCents = table.Column<long>(type: "bigint", nullable: false),
                    CountedCashCents = table.Column<long>(type: "bigint", nullable: false),
                    Explanation = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashClosings", x => new { x.GymId, x.BusinessDate });
                    table.CheckConstraint("CK_CashClosings_Amounts", "[ExpectedCashCents] >= 0 AND [CountedCashCents] >= 0 AND ([ExpectedCashCents] = [CountedCashCents] OR ([Explanation] IS NOT NULL AND [Explanation] <> ''))");
                    table.ForeignKey(
                        name: "FK_CashClosings_GymMemberships_ClosedBy_GymId",
                        columns: x => new { x.ClosedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CashClosingMethods",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    ValidCount = table.Column<int>(type: "int", nullable: false),
                    ValidCents = table.Column<long>(type: "bigint", nullable: false),
                    VoidCount = table.Column<int>(type: "int", nullable: false),
                    VoidCents = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashClosingMethods", x => new { x.GymId, x.BusinessDate, x.Method });
                    table.CheckConstraint("CK_CashClosingMethods_Totals", "[Method] IN (1, 2, 3) AND [ValidCount] >= 0 AND [ValidCents] >= 0 AND [VoidCount] >= 0 AND [VoidCents] >= 0");
                    table.ForeignKey(
                        name: "FK_CashClosingMethods_CashClosings_GymId_BusinessDate",
                        columns: x => new { x.GymId, x.BusinessDate },
                        principalTable: "CashClosings",
                        principalColumns: new[] { "GymId", "BusinessDate" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CashClosings_ClosedBy_GymId",
                table: "CashClosings",
                columns: new[] { "ClosedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_CashClosings_GymId_RequestKey",
                table: "CashClosings",
                columns: new[] { "GymId", "RequestKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("The AddCashClosings migration is forward-only.");
    }
}
