using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassScheduleMigrationTests
{
    private const string Before = "20261202000000_AddReceptionQr";
    private const string Current = "20261203000000_AddClassSchedule";

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Migration_AddsOnlyTenantBoundClassStorage_AndRejectsDowngradeBeforeGeneratingSql(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        Assert.Collection(migration.UpOperations,
            operation =>
            {
                var table = Assert.IsType<CreateTableOperation>(operation);
                Assert.Equal("GymClassSessions", table.Name);
                Assert.Equal("Id", Assert.Single(table.PrimaryKey!.Columns));
                Assert.Equal(new[] { "Capacity", "EndsAt", "GymId", "Id", "IsCancelled", "Name", "Revision", "Room", "StartsAt", "TrainerAccountId" },
                    table.Columns.Select(c => c.Name).Order());
                Assert.Equal("Room", Assert.Single(table.Columns, c => c.IsNullable).Name);
                Assert.All(table.Columns.Where(c => c.Name is "StartsAt" or "EndsAt"), c => Assert.Equal("bigint", c.ColumnType));
                Assert.Equal(new[] { "CK_GymClassSessions_Capacity", "CK_GymClassSessions_Interval", "CK_GymClassSessions_Revision" },
                    table.CheckConstraints.Select(c => c.Name).Order());
                var trainer = Assert.Single(table.ForeignKeys);
                Assert.Equal("GymMemberships", trainer.PrincipalTable);
                Assert.Equal(new[] { "TrainerAccountId", "GymId" }, trainer.Columns);
                Assert.Equal(new[] { "AccountId", "GymId" }, trainer.PrincipalColumns);
                Assert.Equal(ReferentialAction.Restrict, trainer.OnDelete);
            },
            operation =>
            {
                var index = Assert.IsType<CreateIndexOperation>(operation);
                Assert.Equal("GymClassSessions", index.Table);
                Assert.Equal(new[] { "TrainerAccountId", "GymId", "IsCancelled", "StartsAt" }, index.Columns);
            });
        var migrator = db.GetService<IMigrator>();
        var sql = migrator.GenerateScript(Before, Current, options);
        Assert.Contains("CREATE TABLE [GymClassSessions]", sql);
        Assert.Contains("REFERENCES [GymMemberships] ([AccountId], [GymId]) ON DELETE NO ACTION", sql);
        Assert.DoesNotContain("ALTER TABLE", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("INSERT INTO [GymClassSessions]", sql);
        const string message = "The AddClassSchedule migration is forward-only.";
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Current, Before, options)).Message);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
