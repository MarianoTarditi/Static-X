using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassBookingMigrationTests
{
    private const string Before = "20261203000000_AddClassSchedule";
    private const string Current = "20261204000000_AddClassBookings";

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Migration_AddsOnlyTenantBoundBookingStorageAndRefusesRollback(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        Assert.Collection(migration.UpOperations,
            operation =>
            {
                var unique = Assert.IsType<AddUniqueConstraintOperation>(operation);
                Assert.Equal("GymClassSessions", unique.Table);
                Assert.Equal(new[] { "GymId", "Id" }, unique.Columns);
            },
            operation =>
            {
                var table = Assert.IsType<CreateTableOperation>(operation);
                Assert.Equal("ClassBookings", table.Name);
                Assert.Equal("Id", Assert.Single(table.PrimaryKey!.Columns));
                Assert.Equal(new[] { "ClassId", "GymId", "Id", "ReleasedAt", "ReservedAt", "StudentId" }, table.Columns.Select(c => c.Name).Order());
                Assert.Equal("ReleasedAt", Assert.Single(table.Columns, c => c.IsNullable).Name);
                Assert.Collection(table.ForeignKeys,
                    fk => AssertForeignKey(fk, "Alumnos", "StudentId", "GimnasioId"),
                    fk => AssertForeignKey(fk, "GymClassSessions", "ClassId", "GymId"));
            },
            operation =>
            {
                var index = Assert.IsType<CreateIndexOperation>(operation);
                Assert.Equal("ClassBookings", index.Table);
                Assert.Equal(new[] { "GymId", "ClassId", "StudentId" }, index.Columns);
                Assert.True(index.IsUnique);
                Assert.Equal("[ReleasedAt] IS NULL", index.Filter);
            },
            operation =>
            {
                var index = Assert.IsType<CreateIndexOperation>(operation);
                Assert.Equal("ClassBookings", index.Table);
                Assert.Equal(new[] { "GymId", "StudentId" }, index.Columns);
                Assert.False(index.IsUnique);
            });
        var migrator = db.GetService<IMigrator>();
        var sql = migrator.GenerateScript(Before, Current, options);
        Assert.Contains("ALTER TABLE [GymClassSessions] ADD CONSTRAINT [AK_GymClassSessions_GymId_Id] UNIQUE ([GymId], [Id])", sql);
        Assert.Contains("REFERENCES [GymClassSessions] ([GymId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("REFERENCES [Alumnos] ([GimnasioId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ClassBookings_GymId_ClassId_StudentId] ON [ClassBookings] ([GymId], [ClassId], [StudentId]) WHERE [ReleasedAt] IS NULL", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("INSERT INTO [ClassBookings]", sql);
        const string message = "The AddClassBookings migration is forward-only.";
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Current, Before, options)).Message);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static void AssertForeignKey(AddForeignKeyOperation fk, string table, string column, string gymColumn)
    {
        Assert.Equal(table, fk.PrincipalTable);
        Assert.Equal(new[] { "GymId", column }, fk.Columns);
        Assert.Equal(new[] { gymColumn, "Id" }, fk.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, fk.OnDelete);
    }
}
