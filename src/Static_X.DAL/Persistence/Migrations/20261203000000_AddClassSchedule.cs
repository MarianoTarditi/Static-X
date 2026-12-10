using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <inheritdoc />
public partial class AddClassSchedule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymClassSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GymId = table.Column<int>(type: "int", nullable: false),
                TrainerAccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                StartsAt = table.Column<long>(type: "bigint", nullable: false),
                EndsAt = table.Column<long>(type: "bigint", nullable: false),
                Capacity = table.Column<int>(type: "int", nullable: false),
                Room = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymClassSessions", session => session.Id);
                table.CheckConstraint("CK_GymClassSessions_Capacity", "[Capacity] BETWEEN 1 AND 10000");
                table.CheckConstraint("CK_GymClassSessions_Interval",
                    "[StartsAt] >= 0 AND [EndsAt] <= 3155378975999999999 AND [StartsAt] < [EndsAt]");
                table.CheckConstraint("CK_GymClassSessions_Revision", "[Revision] <> '00000000-0000-0000-0000-000000000000'");
                table.ForeignKey("FK_GymClassSessions_GymMemberships_TrainerAccountId_GymId",
                    session => new { session.TrainerAccountId, session.GymId }, "GymMemberships", ["AccountId", "GymId"],
                    onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(
            name: "IX_GymClassSessions_TrainerAccountId_GymId_IsCancelled_StartsAt",
            table: "GymClassSessions", columns: ["TrainerAccountId", "GymId", "IsCancelled", "StartsAt"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassSchedule migration is forward-only.");
}
