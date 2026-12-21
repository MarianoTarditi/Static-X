using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRoutineAiSuggestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RoutineAiSuggestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    RequestedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    BriefJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DraftJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Generator = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Model = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InputTokens = table.Column<int>(type: "int", nullable: true),
                    OutputTokens = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AppliedRoutineRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineAiSuggestions", x => x.Id);
                    table.CheckConstraint("CK_RoutineAiSuggestions_State", "([State] = 1 AND [ResolvedAt] IS NULL AND [AppliedRoutineRevision] IS NULL) OR ([State] = 2 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NOT NULL) OR ([State] = 3 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NULL)");
                    table.CheckConstraint("CK_RoutineAiSuggestions_Tokens", "([InputTokens] IS NULL OR [InputTokens] >= 0) AND ([OutputTokens] IS NULL OR [OutputTokens] >= 0)");
                    table.ForeignKey(
                        name: "FK_RoutineAiSuggestions_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoutineAiSuggestions_GymMemberships_RequestedById_GymId",
                        columns: x => new { x.RequestedById, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoutineAiSuggestions_GymId_StudentId_CreatedAt",
                table: "RoutineAiSuggestions",
                columns: new[] { "GymId", "StudentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RoutineAiSuggestions_RequestedById_GymId",
                table: "RoutineAiSuggestions",
                columns: new[] { "RequestedById", "GymId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [RoutineAiSuggestions] WITH (TABLOCKX, HOLDLOCK))
                    THROW 51000, 'Routine AI suggestion history must be retained; rollback refused.', 1;
                """);
            migrationBuilder.DropTable(
                name: "RoutineAiSuggestions");
        }
    }
}
