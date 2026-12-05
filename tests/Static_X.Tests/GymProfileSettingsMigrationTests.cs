using System.Text.RegularExpressions;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class GymProfileSettingsMigrationTests
{
    [Fact]
    public void Migration_OnlyAddsNullableFields_AndDropsThemOnlyInTheGuardedTransactionBatch()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        const string previous = "20261129000000_AddManualReception";
        const string current = "20261130000000_AddGymProfileSettings";
        var fields = new Dictionary<string, int>
        {
            ["Address"] = 240, ["ContactEmail"] = 254, ["DisplayName"] = 120, ["Phone"] = 40
        };
        var assembly = db.GetService<IMigrationsAssembly>();
        Assert.Equal(new[] { current }, assembly.Migrations.Keys.SkipWhile(id => id != previous).Skip(1));
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        var additions = migration.UpOperations.Select(Assert.IsType<AddColumnOperation>).ToArray();
        Assert.Equal(fields.Keys.Order(), additions.Select(column => column.Name).Order());
        var gym = db.Model.FindEntityType(typeof(Gym))!;
        foreach (var column in additions)
        {
            Assert.Equal("Gimnasios", column.Table);
            Assert.True(column.IsNullable);
            Assert.Equal(fields[column.Name], column.MaxLength);
            Assert.Null(column.DefaultValue);
            Assert.Null(column.DefaultValueSql);
            var property = gym.FindProperty(column.Name)!;
            Assert.True(property.IsNullable);
            Assert.Equal(column.MaxLength, property.GetMaxLength());
        }

        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript(previous, current);
        var down = migrator.GenerateScript(current, previous).ReplaceLineEndings("\n");
        Assert.DoesNotContain("UPDATE [Gimnasios]", up);
        Assert.DoesNotContain("DROP ", up);
        foreach (var (field, length) in fields)
            Assert.Contains($"ALTER TABLE [Gimnasios] ADD [{field}] nvarchar({length}) NULL", up);
        Assert.False(db.Database.HasPendingModelChanges());

        // Without EF's outer transaction wrapper, SQL Server script generation separates commands with GO.
        // Inspect that form offline so transaction wrapping cannot hide a separate destructive command.
        var unwrappedDown = migrator.GenerateScript(current, previous, MigrationsSqlGenerationOptions.NoTransactions)
            .ReplaceLineEndings("\n");
        var batches = Regex.Split(unwrappedDown, @"^[ \t]*GO[ \t]*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        var rollbackBatches = batches.Select((sql, index) => (Sql: sql.Trim(), Index: index))
            .Where(batch => Regex.IsMatch(batch.Sql, @"\b(?:THROW\s+51005|DROP\s+COLUMN)\b", RegexOptions.IgnoreCase))
            .ToArray();
        Assert.True(rollbackBatches.Length == 1,
            "Expected the configured-data guard and all column drops in one SQL Server GO batch. Found:" +
            string.Concat(rollbackBatches.Select(batch => $"\nBatch {batch.Index + 1}: {batch.Sql}")));
        var guardedBatch = Assert.Single(rollbackBatches);

        var operation = Assert.IsType<SqlOperation>(Assert.Single(migration.DownOperations));
        Assert.False(operation.SuppressTransaction);
        Assert.Equal(operation.Sql.ReplaceLineEndings("\n").Trim(), guardedBatch.Sql);
        var begin = down.IndexOf("BEGIN TRANSACTION;", StringComparison.Ordinal);
        var guardedSql = down.IndexOf(guardedBatch.Sql, StringComparison.Ordinal);
        var commit = down.IndexOf("COMMIT;", StringComparison.Ordinal);
        Assert.True(begin >= 0 && begin < guardedSql && guardedSql + guardedBatch.Sql.Length < commit,
            "Expected EF's transaction to span the guarded downgrade SQL.");
        Assert.DoesNotMatch(@"(?i)\bDROP\s+COLUMN\b", down.Remove(guardedSql, guardedBatch.Sql.Length));

        var configuredFields = string.Join(" OR ", fields.Keys.Select(field => $"[{field}] IS NOT NULL"));
        var droppedFields = string.Join(", ", fields.Keys.Select(field => $"[{field}]"));
        var expectedBatch = $"""
            IF XACT_STATE() <> 1
            BEGIN
                THROW 51006, 'Gym profile rollback requires an active, committable transaction.', 1;
            END
            ELSE IF EXISTS (SELECT 1 FROM [Gimnasios] WITH (TABLOCKX, HOLDLOCK) WHERE {configuredFields})
            BEGIN
                THROW 51005, 'Configured gym profiles require separately authorized preservation before rollback.', 1;
            END
            ELSE
            BEGIN
                ALTER TABLE [Gimnasios] DROP COLUMN {droppedFields};
            END;
            """;
        Assert.Equal(Regex.Replace(expectedBatch, @"\s+", " "), Regex.Replace(guardedBatch.Sql, @"\s+", " "));
    }
}
