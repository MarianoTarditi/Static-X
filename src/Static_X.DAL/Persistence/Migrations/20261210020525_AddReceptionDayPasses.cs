using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionDayPasses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.AddColumn<long>(
                name: "ReceptionDayPassPriceCents",
                table: "Gimnasios",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "ReceptionDayPasses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionDayPasses", x => x.Id);
                    table.CheckConstraint("CK_ReceptionDayPasses_Amount", "[AmountCents] BETWEEN 1 AND 10000000000");
                    table.CheckConstraint("CK_ReceptionDayPasses_Method", "[Method] IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_ReceptionDayPasses_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionDayPasses_GymMemberships_ActorId_GymId",
                        columns: x => new { x.ActorId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException', 'DayPass')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_ReceptionDayPassPrice",
                table: "Gimnasios",
                sql: "[ReceptionDayPassPriceCents] BETWEEN 0 AND 10000000000");

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDayPasses_ActorId_GymId",
                table: "ReceptionDayPasses",
                columns: new[] { "ActorId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDayPasses_GymId_BusinessDate_StudentId",
                table: "ReceptionDayPasses",
                columns: new[] { "GymId", "BusinessDate", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDayPasses_GymId_CreatedAt",
                table: "ReceptionDayPasses",
                columns: new[] { "GymId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDayPasses_GymId_RequestId",
                table: "ReceptionDayPasses",
                columns: new[] { "GymId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDayPasses_GymId_StudentId",
                table: "ReceptionDayPasses",
                columns: new[] { "GymId", "StudentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [ReceptionDayPasses] WITH (TABLOCKX, HOLDLOCK)) OR EXISTS (SELECT 1 FROM [ReceptionAttempts] WITH (TABLOCKX, HOLDLOCK) WHERE [Reason] = 'DayPass') THROW 51000, 'Day pass rollback requires an approved archival operation.', 1;");

            migrationBuilder.DropTable(
                name: "ReceptionDayPasses");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Gimnasios_ReceptionDayPassPrice",
                table: "Gimnasios");

            migrationBuilder.DropColumn(
                name: "ReceptionDayPassPriceCents",
                table: "Gimnasios");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException')");
        }
    }
}
