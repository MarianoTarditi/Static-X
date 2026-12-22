using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccessControl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MembershipPermissions",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Module = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipPermissions", x => new { x.AccountId, x.GymId, x.Module, x.Action });
                    table.CheckConstraint("CK_MembershipPermissions_Action", "[Action] BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_MembershipPermissions_Module", "[Module] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_MembershipPermissions_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PermissionGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PermissionGroups", x => x.Id);
                    table.UniqueConstraint("AK_PermissionGroups_Id_GymId", x => new { x.Id, x.GymId });
                    table.CheckConstraint("CK_PermissionGroups_Gym", "[GymId] > 0");
                    table.ForeignKey(
                        name: "FK_PermissionGroups_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PermissionGroupGrants",
                columns: table => new
                {
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    Module = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PermissionGroupGrants", x => new { x.GroupId, x.Module, x.Action });
                    table.CheckConstraint("CK_PermissionGroupGrants_Action", "[Action] BETWEEN 1 AND 5");
                    table.CheckConstraint("CK_PermissionGroupGrants_Module", "[Module] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_PermissionGroupGrants_PermissionGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "PermissionGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PermissionGroupMembers",
                columns: table => new
                {
                    GroupId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PermissionGroupMembers", x => new { x.GroupId, x.AccountId });
                    table.ForeignKey(
                        name: "FK_PermissionGroupMembers_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PermissionGroupMembers_PermissionGroups_GroupId_GymId",
                        columns: x => new { x.GroupId, x.GymId },
                        principalTable: "PermissionGroups",
                        principalColumns: new[] { "Id", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGroupMembers_AccountId_GymId",
                table: "PermissionGroupMembers",
                columns: new[] { "AccountId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGroupMembers_GroupId_GymId",
                table: "PermissionGroupMembers",
                columns: new[] { "GroupId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGroups_GymId_Default",
                table: "PermissionGroups",
                column: "GymId",
                unique: true,
                filter: "[IsDefault] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGroups_GymId_Name",
                table: "PermissionGroups",
                columns: new[] { "GymId", "Name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MembershipPermissions");

            migrationBuilder.DropTable(
                name: "PermissionGroupGrants");

            migrationBuilder.DropTable(
                name: "PermissionGroupMembers");

            migrationBuilder.DropTable(
                name: "PermissionGroups");
        }
    }
}
