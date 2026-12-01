using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddUnifiedIdentityMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Never infer person identity or membership from legacy email or link data.
            // This preparatory migration is not authorization to reset or transition a database.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [AspNetUsers] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [Alumnos] WITH (TABLOCKX, HOLDLOCK) WHERE [AccountId] IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM [ActivationInvitations] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [ActivationOutbox] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [ProvisioningRequests] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [TenantInvitationRequests] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [PasswordRecoveryOutbox] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [Payments] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [GymPassPrices] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [StudentRoutines] WITH (TABLOCKX, HOLDLOCK))
                BEGIN
                    ;THROW 51000, 'Unified identity requires an empty legacy identity and linked-data boundary. A separately authorized reset or reviewed transition is required; no identities are merged or deleted.', 1;
                END;
                """);

            migrationBuilder.AddColumn<bool>(
                name: "IsEnabled",
                table: "Gimnasios",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>("IsPlatformAdministrator", "AspNetUsers", "bit", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>("RequiresOwnershipAcceptance", "ActivationInvitations", "bit", nullable: false, defaultValue: false);
            migrationBuilder.DropCheckConstraint("CK_AspNetUsers_RoleGym", "AspNetUsers");
            migrationBuilder.DropCheckConstraint("CK_AspNetUsers_StudentSuspension", "AspNetUsers");
            migrationBuilder.DropIndex("GlobalEmailIndex", "AspNetUsers");
            migrationBuilder.DropIndex("IX_AspNetUsers_GymId_NormalizedEmail", "AspNetUsers");
            migrationBuilder.DropIndex("EmailIndex", "AspNetUsers");
            migrationBuilder.CreateIndex("EmailIndex", "AspNetUsers", "NormalizedEmail", unique: true);
            migrationBuilder.CreateIndex("IX_AspNetUsers_GymId", "AspNetUsers", "GymId");
            migrationBuilder.DropIndex("IX_Alumnos_AccountId", "Alumnos");
            migrationBuilder.CreateIndex("IX_Alumnos_AccountId", "Alumnos", "AccountId");
            migrationBuilder.CreateIndex("IX_Alumnos_GimnasioId_AccountId", "Alumnos", new[] { "GimnasioId", "AccountId" }, unique: true, filter: "[AccountId] IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "GymMemberships",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    IsAccepted = table.Column<bool>(type: "bit", nullable: false),
                    IsBlocked = table.Column<bool>(type: "bit", nullable: false),
                    StudentAccessSuspended = table.Column<bool>(type: "bit", nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymMemberships", x => new { x.AccountId, x.GymId }).Annotation("SqlServer:Clustered", false);
                    table.CheckConstraint("CK_GymMemberships_Gym", "[GymId] > 0");
                    table.CheckConstraint("CK_GymMemberships_Revision", "[Revision] <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("CK_GymMemberships_Role", "[Role] IN ('GymAdmin', 'Trainer', 'Student')");
                    table.CheckConstraint("CK_GymMemberships_StudentSuspension", "[StudentAccessSuspended] = 0 OR ([IsEnabled] = 0 AND [Role] = 'Student')");
                    table.ForeignKey(
                        name: "FK_GymMemberships_AspNetUsers_AccountId",
                        column: x => x.AccountId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GymMemberships_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GymMemberships_GymId",
                table: "GymMemberships",
                column: "GymId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [GymMemberships] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [AspNetUsers] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [ActivationInvitations] WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (SELECT 1 FROM [Gimnasios] WITH (TABLOCKX, HOLDLOCK) WHERE [IsEnabled] = 0)
                BEGIN
                    ;THROW 51001, 'Rollback would discard membership or gym suspension state. A separately authorized reviewed transition is required.', 1;
                END;
                """);

            migrationBuilder.DropTable(
                name: "GymMemberships");

            migrationBuilder.DropIndex("IX_Alumnos_GimnasioId_AccountId", "Alumnos");
            migrationBuilder.DropIndex("IX_Alumnos_AccountId", "Alumnos");
            migrationBuilder.CreateIndex("IX_Alumnos_AccountId", "Alumnos", "AccountId", unique: true, filter: "[AccountId] IS NOT NULL");
            migrationBuilder.DropIndex("EmailIndex", "AspNetUsers");
            migrationBuilder.DropIndex("IX_AspNetUsers_GymId", "AspNetUsers");
            migrationBuilder.CreateIndex("EmailIndex", "AspNetUsers", "NormalizedEmail");
            migrationBuilder.CreateIndex("GlobalEmailIndex", "AspNetUsers", "NormalizedEmail", unique: true, filter: "[GymId] IS NULL");
            migrationBuilder.CreateIndex("IX_AspNetUsers_GymId_NormalizedEmail", "AspNetUsers", new[] { "GymId", "NormalizedEmail" }, unique: true, filter: "[GymId] IS NOT NULL");
            migrationBuilder.AddCheckConstraint("CK_AspNetUsers_RoleGym", "AspNetUsers", "([Role] = 'SuperAdmin' AND [GymId] IS NULL) OR ([Role] IN ('GymAdmin', 'Trainer', 'Student') AND [GymId] IS NOT NULL)");
            migrationBuilder.AddCheckConstraint("CK_AspNetUsers_StudentSuspension", "AspNetUsers", "[StudentAccessSuspended] = 0 OR ([IsEnabled] = 0 AND [Role] = 'Student')");
            migrationBuilder.DropColumn("IsPlatformAdministrator", "AspNetUsers");
            migrationBuilder.DropColumn("RequiresOwnershipAcceptance", "ActivationInvitations");

            migrationBuilder.DropColumn(
                name: "IsEnabled",
                table: "Gimnasios");
        }
    }
}
