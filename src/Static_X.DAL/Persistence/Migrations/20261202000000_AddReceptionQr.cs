using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <inheritdoc />
public partial class AddReceptionQr : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "PassId", table: "ReceptionAttempts", type: "uniqueidentifier", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_ReceptionAttempts_PassId", table: "ReceptionAttempts", column: "PassId",
            unique: true, filter: "[PassId] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddReceptionQr migration is forward-only.");
}
