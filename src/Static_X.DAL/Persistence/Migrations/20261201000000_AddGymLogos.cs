using Microsoft.EntityFrameworkCore.Migrations;

namespace Static_X.DAL.Persistence.Migrations;

/// <inheritdoc />
public partial class AddGymLogos : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GymLogos",
            columns: table => new
            {
                GymId = table.Column<int>(type: "int", nullable: false),
                Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                MediaType = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GymLogos", logo => logo.GymId);
                table.CheckConstraint("CK_GymLogos_ContentSize", "DATALENGTH([Content]) BETWEEN 1 AND 1048576");
                table.ForeignKey("FK_GymLogos_Gimnasios_GymId", logo => logo.GymId, "Gimnasios", "Id",
                    onDelete: ReferentialAction.Restrict);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF XACT_STATE() <> 1
            BEGIN
                THROW 51008, 'Gym logo rollback requires an active, committable transaction.', 1;
            END
            ELSE IF EXISTS (SELECT 1 FROM [GymLogos] WITH (TABLOCKX, HOLDLOCK))
            BEGIN
                THROW 51007, 'Stored gym logos require separately authorized preservation before rollback.', 1;
            END
            ELSE
            BEGIN
                DROP TABLE [GymLogos];
            END;
            """);
    }
}
