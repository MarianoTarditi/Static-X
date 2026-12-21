using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PermissionGroupGrants_Module",
                table: "PermissionGroupGrants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipPermissions_Module",
                table: "MembershipPermissions");

            migrationBuilder.CreateTable(
                name: "PaymentAuditEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Event = table.Column<int>(type: "int", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ActorName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: true),
                    StudentName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    PaymentId = table.Column<long>(type: "bigint", nullable: true),
                    AmountCents = table.Column<long>(type: "bigint", nullable: true),
                    Method = table.Column<int>(type: "int", nullable: true),
                    PaidUntilBefore = table.Column<DateOnly>(type: "date", nullable: true),
                    PaidUntilAfter = table.Column<DateOnly>(type: "date", nullable: true),
                    Detail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Before = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    After = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IpAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    DeviceLabel = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAuditEntries", x => x.Id);
                    table.CheckConstraint("CK_PaymentAuditEntries_Event", "[Event] BETWEEN 1 AND 4");
                    table.CheckConstraint("CK_PaymentAuditEntries_Gym", "[GymId] > 0");
                });

            migrationBuilder.CreateTable(
                name: "SessionAuditEntries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Event = table.Column<int>(type: "int", nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SessionExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailureReason = table.Column<int>(type: "int", nullable: true),
                    AdministratorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    AdministratorEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    IpAddress = table.Column<string>(type: "nvarchar(45)", maxLength: 45, nullable: true),
                    UserAgent = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    DeviceLabel = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionAuditEntries", x => x.Id);
                    table.CheckConstraint("CK_SessionAuditEntries_Event", "[Event] BETWEEN 1 AND 9");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PermissionGroupGrants_Module",
                table: "PermissionGroupGrants",
                sql: "[Module] BETWEEN 1 AND 6");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipPermissions_Module",
                table: "MembershipPermissions",
                sql: "[Module] BETWEEN 1 AND 6");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAuditEntries_GymId_OccurredAtUtc",
                table: "PaymentAuditEntries",
                columns: new[] { "GymId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAuditEntries_GymId_StudentId_Id",
                table: "PaymentAuditEntries",
                columns: new[] { "GymId", "StudentId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionAuditEntries_AccountId_OccurredAtUtc",
                table: "SessionAuditEntries",
                columns: new[] { "AccountId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SessionAuditEntries_OccurredAtUtc",
                table: "SessionAuditEntries",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SessionAuditEntries_SessionId",
                table: "SessionAuditEntries",
                column: "SessionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentAuditEntries");

            migrationBuilder.DropTable(
                name: "SessionAuditEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PermissionGroupGrants_Module",
                table: "PermissionGroupGrants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipPermissions_Module",
                table: "MembershipPermissions");

            // The audit module (6) disappears with this migration, so its grants are removed before the old range returns.
            migrationBuilder.Sql("DELETE FROM [PermissionGroupGrants] WHERE [Module] = 6; DELETE FROM [MembershipPermissions] WHERE [Module] = 6;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PermissionGroupGrants_Module",
                table: "PermissionGroupGrants",
                sql: "[Module] BETWEEN 1 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipPermissions_Module",
                table: "MembershipPermissions",
                sql: "[Module] BETWEEN 1 AND 5");
        }
    }
}
