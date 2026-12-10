using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGymPlanPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.AddColumn<long>(
                name: "PlanId",
                table: "GymPassPrices",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "EffectiveFrom" },
                unique: true,
                filter: "[PlanId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_PlanId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "PlanId", "EffectiveFrom" },
                unique: true,
                filter: "[PlanId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_GymPassPrices_GymPlans_GymId_PlanId",
                table: "GymPassPrices",
                columns: new[] { "GymId", "PlanId" },
                principalTable: "GymPlans",
                principalColumns: new[] { "GymId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [GymPassPrices] WITH (TABLOCKX, HOLDLOCK) WHERE [PlanId] IS NOT NULL) THROW 51000, 'Plan price rollback requires an approved archival operation.', 1;");

            migrationBuilder.DropForeignKey(
                name: "FK_GymPassPrices_GymPlans_GymId_PlanId",
                table: "GymPassPrices");

            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_PlanId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.DropColumn(
                name: "PlanId",
                table: "GymPassPrices");

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "EffectiveFrom" },
                unique: true);
        }
    }
}
