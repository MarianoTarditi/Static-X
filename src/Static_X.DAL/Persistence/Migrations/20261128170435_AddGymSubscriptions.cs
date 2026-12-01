using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGymSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Legacy enabled gyms have no reviewed operational/billing start. Never invent one.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Gimnasios] WITH (TABLOCKX, HOLDLOCK))
                    THROW 51002, 'Existing gyms require a separately authorized lifecycle transition; no historical subscription is inferred.', 1;
                """);
            migrationBuilder.CreateTable(
                name: "GymSubscriptionEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    PeriodSequence = table.Column<int>(type: "int", nullable: true),
                    PeriodStartUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PeriodEndUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RequestKey = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Fingerprint = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ResultDebtCents = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymSubscriptionEntries", x => x.Id);
                    table.CheckConstraint("CK_GymSubscriptionEntries_Amounts", "[AmountCents] >= 0 AND [ResultDebtCents] >= 0");
                    table.CheckConstraint("CK_GymSubscriptionEntries_Kind", "[Kind] IN ('Charge','Payment','Price','Enable','Suspend','Resume')");
                    table.CheckConstraint("CK_GymSubscriptionEntries_Period", "([Kind] = 'Charge' AND [PeriodSequence] IS NOT NULL AND [PeriodSequence] >= 0 AND [PeriodStartUtc] IS NOT NULL AND [PeriodEndUtc] IS NOT NULL AND [PeriodEndUtc] > [PeriodStartUtc] AND [AmountCents] > 0) OR ([Kind] <> 'Charge' AND [PeriodSequence] IS NULL)");
                    table.ForeignKey(
                        name: "FK_GymSubscriptionEntries_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GymSubscriptionEntries_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GymSubscriptions",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MonthlyPriceCents = table.Column<long>(type: "bigint", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SuspendedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PausedTicks = table.Column<long>(type: "bigint", nullable: false),
                    NextSequence = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymSubscriptions", x => x.GymId);
                    table.CheckConstraint("CK_GymSubscriptions_Amounts", "[MonthlyPriceCents] >= 0 AND [PausedTicks] >= 0 AND [NextSequence] >= 0");
                    table.CheckConstraint("CK_GymSubscriptions_Start", "[SuspendedAtUtc] IS NULL OR [StartedAtUtc] IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_GymSubscriptions_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GymSubscriptionEntries_ActorId",
                table: "GymSubscriptionEntries",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_GymSubscriptionEntries_GymId_PeriodSequence",
                table: "GymSubscriptionEntries",
                columns: new[] { "GymId", "PeriodSequence" },
                unique: true,
                filter: "[PeriodSequence] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GymSubscriptionEntries_GymId_RecordedAtUtc",
                table: "GymSubscriptionEntries",
                columns: new[] { "GymId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_GymSubscriptionEntries_GymId_RequestKey",
                table: "GymSubscriptionEntries",
                columns: new[] { "GymId", "RequestKey" },
                unique: true,
                filter: "[RequestKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [GymSubscriptionEntries] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [GymSubscriptions] WITH (TABLOCKX, HOLDLOCK))
                    THROW 51003, 'Subscription history and lifecycle state require separately authorized preservation before rollback.', 1;
                """);
            migrationBuilder.DropTable(
                name: "GymSubscriptionEntries");

            migrationBuilder.DropTable(
                name: "GymSubscriptions");
        }
    }
}
