using System.Text.RegularExpressions;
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

    [Fact]
    public void Migration_EmptyTableGuardAndDropShareOneCommittableTransactionBatch()
    {
        using var db = CreateSqlServerModel();
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        var operation = Assert.IsType<SqlOperation>(Assert.Single(migration.DownOperations));
        Assert.False(operation.SuppressTransaction);

        const string expected = """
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
            """;
        Assert.Equal(expected.ReplaceLineEndings(), operation.Sql.ReplaceLineEndings());
        var migrator = db.GetService<IMigrator>();
        var unwrapped = migrator.GenerateScript(Current, Previous, MigrationsSqlGenerationOptions.NoTransactions);
        var batches = Regex.Split(unwrapped, @"^[ \t]*GO[ \t]*\r?$", RegexOptions.Multiline);
        var batch = Assert.Single(batches, sql => sql.Contains("THROW 5100") || sql.Contains("DROP TABLE"));
        Assert.Equal(expected.ReplaceLineEndings(), batch.Trim().ReplaceLineEndings());

        var down = migrator.GenerateScript(Current, Previous).ReplaceLineEndings();
        var begin = down.IndexOf("BEGIN TRANSACTION;", StringComparison.Ordinal);
        var guarded = down.IndexOf(expected.ReplaceLineEndings(), StringComparison.Ordinal);
        var commit = down.IndexOf("COMMIT;", StringComparison.Ordinal);
        Assert.True(begin >= 0 && begin < guarded && guarded < commit);
        Assert.DoesNotContain("DROP TABLE", down.Remove(guarded, expected.ReplaceLineEndings().Length));
    }

    private static StaticXDbContext CreateSqlServerModel() =>
        new(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
}
