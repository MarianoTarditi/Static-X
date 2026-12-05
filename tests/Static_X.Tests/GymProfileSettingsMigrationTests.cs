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
    public void Migration_OnlyAddsNullableFields_AndGuardsRollbackBeforeDroppingThem()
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
        var down = migrator.GenerateScript(current, previous);
        Assert.DoesNotContain("UPDATE [Gimnasios]", up);
        Assert.DoesNotContain("DROP ", up);
        var guard = Assert.IsType<SqlOperation>(migration.DownOperations[0]);
        Assert.False(guard.SuppressTransaction);
        Assert.Contains("WITH (TABLOCKX, HOLDLOCK)", guard.Sql);
        Assert.Equal(fields.Keys.Order(), migration.DownOperations.Skip(1)
            .Select(operation => Assert.IsType<DropColumnOperation>(operation).Name).Order());
        foreach (var (field, length) in fields)
        {
            Assert.Contains($"ALTER TABLE [Gimnasios] ADD [{field}] nvarchar({length}) NULL", up);
            Assert.Contains($"[{field}] IS NOT NULL", guard.Sql);
            var rejection = down.IndexOf("THROW 51005", StringComparison.Ordinal);
            var drop = down.IndexOf($"DROP COLUMN [{field}]", StringComparison.Ordinal);
            Assert.True(rejection >= 0 && drop > rejection);
        }
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
