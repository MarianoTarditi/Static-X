using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionMigrationTests
{
    [Fact]
    public void Migration_IsAdditive_GuardsLegacyGymsAndRollback_AndMatchesCurrentModelOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var type = Assert.Single(assembly.Migrations, m => m.Key.EndsWith("_AddGymSubscriptions", StringComparison.Ordinal));
        var migration = assembly.CreateMigration(type.Value, db.Database.ProviderName!);
        var guard = Assert.IsType<SqlOperation>(migration.UpOperations[0]);
        Assert.Contains("[Gimnasios] WITH (TABLOCKX, HOLDLOCK)", guard.Sql);
        Assert.Contains("THROW 51002", guard.Sql);
        Assert.False(guard.SuppressTransaction);
        Assert.Equal(new[] { "GymSubscriptionEntries", "GymSubscriptions" }, migration.UpOperations.OfType<CreateTableOperation>().Select(t => t.Name).Order());
        Assert.DoesNotContain(migration.UpOperations, op => op is UpdateDataOperation or InsertDataOperation or DeleteDataOperation or AlterColumnOperation or DropColumnOperation);
        Assert.All(migration.UpOperations.OfType<CreateTableOperation>().SelectMany(t => t.ForeignKeys), fk => Assert.Equal(ReferentialAction.Restrict, fk.OnDelete));
        var unique = migration.UpOperations.OfType<CreateIndexOperation>().Where(i => i.IsUnique).ToArray();
        Assert.Equal(2, unique.Length);
        Assert.Contains(unique, i => i.Columns.SequenceEqual(new[] { "GymId", "PeriodSequence" }));
        Assert.Contains(unique, i => i.Columns.SequenceEqual(new[] { "GymId", "RequestKey" }));
        var down = Assert.IsType<SqlOperation>(migration.DownOperations[0]);
        Assert.Contains("[GymSubscriptionEntries] WITH (TABLOCKX, HOLDLOCK)", down.Sql);
        Assert.Contains("[GymSubscriptions] WITH (TABLOCKX, HOLDLOCK)", down.Sql);
        Assert.Contains("THROW 51003", down.Sql);
        var model = db.GetService<IDesignTimeModel>().Model;
        Assert.True(model.FindEntityType(typeof(GymSubscription))!.FindProperty(nameof(GymSubscription.Revision))!.IsConcurrencyToken);
        Assert.False(db.Database.HasPendingModelChanges());
        var target = db.GetService<IModelRuntimeInitializer>().Initialize(migration.TargetModel, designTime: true);
        var sql = string.Join("\n", db.GetService<IMigrationsSqlGenerator>().Generate(migration.UpOperations, target).Select(c => c.CommandText));
        Assert.True(sql.IndexOf("THROW 51002", StringComparison.Ordinal) < sql.IndexOf("CREATE TABLE", StringComparison.Ordinal));
        Assert.DoesNotContain("UPDATE ", sql, StringComparison.OrdinalIgnoreCase);
    }
}
