using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionMigrationTests
{
    [Fact]
    public void Migration_OnlyAddsReceptionAuditWithTenantForeignKey_AndGeneratesSqlOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        const string previous = "20261128170435_AddGymSubscriptions";
        const string current = "20261129000000_AddManualReception";
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        Assert.Collection(migration.UpOperations,
            operation =>
            {
                var table = Assert.IsType<CreateTableOperation>(operation);
                Assert.Equal("ReceptionAttempts", table.Name);
                Assert.Equal(new[] { "ActorId", "BusinessDate", "GymId", "Id", "OccurredAt", "Reason", "StudentId" },
                    table.Columns.Select(c => c.Name).Order());
                Assert.All(table.Columns, column => Assert.False(column.IsNullable));
                var ficha = Assert.Single(table.ForeignKeys);
                Assert.Equal("Alumnos", ficha.PrincipalTable);
                Assert.Equal(new[] { "GymId", "StudentId" }, ficha.Columns);
                Assert.Equal(new[] { "GimnasioId", "Id" }, ficha.PrincipalColumns);
                Assert.Equal(ReferentialAction.Restrict, ficha.OnDelete);
            },
            operation =>
            {
                var index = Assert.IsType<CreateIndexOperation>(operation);
                Assert.Equal("ReceptionAttempts", index.Table);
                Assert.Equal(new[] { "GymId", "StudentId" }, index.Columns);
            });

        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript(previous, current);
        Assert.Contains("CREATE TABLE [ReceptionAttempts]", up);
        Assert.Contains("REFERENCES [Alumnos] ([GimnasioId], [Id]) ON DELETE NO ACTION", up);
        Assert.DoesNotContain("ALTER TABLE", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.DoesNotContain("INSERT INTO [ReceptionAttempts]", up);
        var down = migrator.GenerateScript(current, previous);
        Assert.Contains("WITH (TABLOCKX, HOLDLOCK)", down);
        Assert.True(down.IndexOf("THROW 51004", StringComparison.Ordinal) < down.IndexOf("DROP TABLE [ReceptionAttempts]", StringComparison.Ordinal));
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
