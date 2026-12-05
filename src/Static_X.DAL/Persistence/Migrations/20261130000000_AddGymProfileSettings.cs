using Microsoft.EntityFrameworkCore.Migrations;

namespace Static_X.DAL.Persistence.Migrations;

/// <inheritdoc />
public partial class AddGymProfileSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Address", table: "Gimnasios", type: "nvarchar(240)", maxLength: 240, nullable: true);
        migrationBuilder.AddColumn<string>(name: "ContactEmail", table: "Gimnasios", type: "nvarchar(254)", maxLength: 254, nullable: true);
        migrationBuilder.AddColumn<string>(name: "DisplayName", table: "Gimnasios", type: "nvarchar(120)", maxLength: 120, nullable: true);
        migrationBuilder.AddColumn<string>(name: "Phone", table: "Gimnasios", type: "nvarchar(40)", maxLength: 40, nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF XACT_STATE() <> 1
            BEGIN
                THROW 51006, 'Gym profile rollback requires an active, committable transaction.', 1;
            END
            ELSE IF EXISTS (SELECT 1 FROM [Gimnasios] WITH (TABLOCKX, HOLDLOCK)
                            WHERE [Address] IS NOT NULL OR [ContactEmail] IS NOT NULL OR [DisplayName] IS NOT NULL OR [Phone] IS NOT NULL)
            BEGIN
                THROW 51005, 'Configured gym profiles require separately authorized preservation before rollback.', 1;
            END
            ELSE
            BEGIN
                ALTER TABLE [Gimnasios] DROP COLUMN [Address], [ContactEmail], [DisplayName], [Phone];
            END;
            """);
    }
}
