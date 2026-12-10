using System.Data.Common;
using System.Reflection;
using DAL;
using DAL.Repositories.Implementation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionMigrationTests
{
    private const string BeforeQr = "20261201000000_AddGymLogos";
    private const string Qr = "20261202000000_AddReceptionQr";

    [Fact]
    public void QrReplayLookup_UsesParameterizedReadCommittedLockOnSqlServerOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var repository = new ReceptionRepository(db);
        var passId = Guid.NewGuid();
        // Inspect the actual private query without opening a connection or widening the repository contract.
        var lookup = typeof(ReceptionRepository).GetMethod("ConsumedPassQuery", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(lookup);
        var query = Assert.IsAssignableFrom<IQueryable<int>>(lookup.Invoke(repository, [passId]));
        using var command = query.Take(1).CreateDbCommand();
        var parameter = Assert.Single(command.Parameters.Cast<DbParameter>(), p => Equals(p.Value, passId));
        var placeholder = "@" + parameter.ParameterName.TrimStart('@');
        var expected = $"SELECT 1 AS [Value] FROM [ReceptionAttempts] WITH (READCOMMITTEDLOCK) WHERE [PassId] = {placeholder}";
        Assert.True(command.CommandText.Contains(expected, StringComparison.Ordinal), command.CommandText);
        Assert.DoesNotContain(passId.ToString(), command.CommandText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void QrMigration_AddsOnlyNullablePassIdentityAndUniqueFilter()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Qr], db.Database.ProviderName!);
        Assert.Collection(migration.UpOperations,
            operation =>
            {
                var column = Assert.IsType<AddColumnOperation>(operation);
                Assert.Equal(("ReceptionAttempts", "PassId", "uniqueidentifier", true),
                    (column.Table, column.Name, column.ColumnType, column.IsNullable));
                Assert.Null(column.DefaultValue);
                Assert.Null(column.DefaultValueSql);
            },
            operation =>
            {
                var index = Assert.IsType<CreateIndexOperation>(operation);
                Assert.Equal("ReceptionAttempts", index.Table);
                Assert.Equal("PassId", Assert.Single(index.Columns));
                Assert.True(index.IsUnique);
                Assert.Equal("[PassId] IS NOT NULL", index.Filter);
            });
        var up = db.GetService<IMigrator>().GenerateScript(BeforeQr, Qr);
        Assert.Contains("ALTER TABLE [ReceptionAttempts] ADD [PassId] uniqueidentifier NULL", up);
        Assert.Contains("CREATE UNIQUE INDEX [IX_ReceptionAttempts_PassId]", up);
        Assert.Contains("WHERE [PassId] IS NOT NULL", up);
        Assert.DoesNotContain("UPDATE [ReceptionAttempts]", up);
        Assert.DoesNotContain("DROP TABLE", up);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.Idempotent | MigrationsSqlGenerationOptions.NoTransactions)]
    public void QrMigration_RejectsDowngradeBeforeReturningAnySql(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        const string message = "The AddReceptionQr migration is forward-only.";
        var migrator = db.GetService<IMigrator>();
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migrator.GenerateScript(Qr, BeforeQr, options)).Message);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Qr], db.Database.ProviderName!);
        Assert.Equal(message, Assert.Throws<NotSupportedException>(() => migration.DownOperations).Message);
    }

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
