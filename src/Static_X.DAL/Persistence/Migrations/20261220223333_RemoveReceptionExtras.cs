using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveReceptionExtras : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceptionDayPasses");

            migrationBuilder.DropIndex(
                name: "IX_ReceptionAttempts_PassId",
                table: "ReceptionAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Gimnasios_ReceptionDayPassPrice",
                table: "Gimnasios");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Gimnasios_ReceptionGraceDays",
                table: "Gimnasios");

            migrationBuilder.DropColumn(
                name: "PassId",
                table: "ReceptionAttempts");

            migrationBuilder.DropColumn(
                name: "ReceptionDayPassPriceCents",
                table: "Gimnasios");

            migrationBuilder.DropColumn(
                name: "ReceptionGraceDays",
                table: "Gimnasios");

            // Retired admitted reasons (grace period, authorized exception, day pass) were admissions; keep them counted as
            // admitted history by mapping them to the generic paid-coverage admission before the narrower constraint applies.
            migrationBuilder.Sql(
                "UPDATE [ReceptionAttempts] SET [Reason] = 'PaidCoverage' WHERE [Reason] IN ('GracePeriod', 'AuthorizedException', 'DayPass');");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'CoverageExpiringSoon')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts");

            migrationBuilder.AddColumn<Guid>(
                name: "PassId",
                table: "ReceptionAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ReceptionDayPassPriceCents",
                table: "Gimnasios",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "ReceptionGraceDays",
                table: "Gimnasios",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ReceptionDayPasses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false)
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

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionAttempts_PassId",
                table: "ReceptionAttempts",
                column: "PassId",
                unique: true,
                filter: "[PassId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReceptionAttempts_Reason",
                table: "ReceptionAttempts",
                sql: "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException', 'DayPass')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_ReceptionDayPassPrice",
                table: "Gimnasios",
                sql: "[ReceptionDayPassPriceCents] BETWEEN 0 AND 10000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Gimnasios_ReceptionGraceDays",
                table: "Gimnasios",
                sql: "[ReceptionGraceDays] BETWEEN 0 AND 3");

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
    }
}
