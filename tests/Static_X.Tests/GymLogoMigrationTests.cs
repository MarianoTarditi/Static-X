using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class GymLogoMigrationTests
{
    private const string Previous = "20261130000000_AddGymProfileSettings";
    private const string Current = "20261201000000_AddGymLogos";

    [Fact]
    public void Migration_AddsOnlyOneBoundedLogoPerGym_AndMatchesTheModel()
    {
        using var db = CreateSqlServerModel();
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        var table = Assert.IsType<CreateTableOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal("GymLogos", table.Name);
        Assert.Equal(new[] { "Content", "GymId", "MediaType" }, table.Columns.Select(column => column.Name).Order());
        Assert.All(table.Columns, column => Assert.False(column.IsNullable));
        Assert.Equal(new[] { "GymId" }, table.PrimaryKey!.Columns);
        var foreignKey = Assert.Single(table.ForeignKeys);
        Assert.Equal(new[] { "GymId" }, foreignKey.Columns);
        Assert.Equal("Gimnasios", foreignKey.PrincipalTable);
        Assert.Equal(new[] { "Id" }, foreignKey.PrincipalColumns);
        Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDelete);
        Assert.Equal("DATALENGTH([Content]) BETWEEN 1 AND 1048576", Assert.Single(table.CheckConstraints).Sql);
        var gym = db.Model.FindEntityType(typeof(Gym))!;
        Assert.Null(gym.FindNavigation("Logo"));
        Assert.DoesNotContain(gym.GetProperties(), property => property.ClrType == typeof(byte[]));
        Assert.False(db.Database.HasPendingModelChanges());

        var sql = db.GetService<IMigrator>().GenerateScript(Previous, Current);
        Assert.Contains("CREATE TABLE [GymLogos]", sql);
        Assert.Contains("[Content] varbinary(max) NOT NULL", sql);
        Assert.Contains("[MediaType] varchar(10) NOT NULL", sql);
        Assert.DoesNotContain("ALTER TABLE [Gimnasios]", sql);
    }

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.Idempotent | MigrationsSqlGenerationOptions.NoTransactions)]
    public void Migration_RejectsDowngradeBeforeReturningAnySql(MigrationsSqlGenerationOptions options)
    {
        using var db = CreateSqlServerModel();
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        const string message = "The AddGymLogos migration is forward-only.";
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
        var migrator = db.GetService<IMigrator>();
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Current, Previous, options)).Message);
    }

    private static StaticXDbContext CreateSqlServerModel() =>
        new(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
}
