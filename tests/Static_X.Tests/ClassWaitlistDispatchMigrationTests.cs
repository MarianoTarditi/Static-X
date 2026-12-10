using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System.Reflection;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistDispatchMigrationTests
{
    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Dispatch_MigrationIsSchemaOnlyForwardOnlyAndSnapshotMatchesOffline(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        const string current = "20261208000000_AddClassWaitlistDispatch";
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        Assert.Equal(5, migration.UpOperations.Count);
        Assert.Equal("CK_ClassWaitlistNotices_State", Assert.IsType<DropCheckConstraintOperation>(migration.UpOperations[0]).Name);
        var columns = migration.UpOperations.OfType<AddColumnOperation>().ToArray();
        Assert.Equal(new[] { "DispatchStartedAt", "ProviderMessageId" }, columns.Select(c => c.Name));
        Assert.All(columns, column =>
        {
            Assert.Equal("ClassWaitlistNotices", column.Table);
            Assert.True(column.IsNullable);
            Assert.Null(column.DefaultValue);
            Assert.Null(column.DefaultValueSql);
        });
        Assert.Equal(2, migration.UpOperations.OfType<AddCheckConstraintOperation>().Count());
        var sql = db.GetService<IMigrator>().GenerateScript("20261207135119_AddWaitlistWhatsAppConsent", current, options);
        Assert.Contains("ADD [DispatchStartedAt] datetimeoffset NULL", sql);
        Assert.Contains("ADD [ProviderMessageId] nvarchar(512) NULL", sql);
        Assert.Contains("CK_ClassWaitlistNotices_Dispatch", sql);
        Assert.DoesNotContain("UPDATE [", sql);
        Assert.DoesNotContain("INSERT INTO [ClassWaitlistNotices]", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("DROP COLUMN", sql);
        Assert.Throws<NotSupportedException>(() => migration.DownOperations);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public void Dispatch_PollingIsBoundedOrderedTenantScopedAndExcludesSimulationRetriesOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var repo = new ClassScheduleRepository(db, TimeProvider.System);
        var query = (IQueryable<ClassWaitlistNotice>)typeof(ClassScheduleRepository)
            .GetMethod("DispatchCandidates", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(repo, [1, new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)])!;
        var sql = query.ToQueryString();
        Assert.Contains("TOP(", sql);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("[GymId] =", sql);
        Assert.Contains("[State] = 0", sql);
        Assert.Contains("[Attempts] = 0", sql);
        Assert.Contains("[NextAttemptAt] <=", sql);
        Assert.DoesNotContain("OFFSET", sql);
    }
}
