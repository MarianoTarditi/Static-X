using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistDispatchStatusMigrationTests
{
    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void StatusMigration_IsAdditiveForwardOnlyAndDoesNotAdoptHistoricalAttempts(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        const string previous = "20261208000000_AddClassWaitlistDispatch";
        const string current = "20261208010000_AddClassWaitlistDispatchStatus";
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        Assert.Equal(8, migration.UpOperations.Count);
        var columns = migration.UpOperations.OfType<AddColumnOperation>().ToArray();
        Assert.Equal(new[] { "DispatchWabaId", "DispatchPhoneNumberId", "StatusMessageId", "DeliveryEvidence", "StatusConflict" }, columns.Select(c => c.Name));
        Assert.All(columns.Take(3), column => { Assert.True(column.IsNullable); Assert.Null(column.DefaultValue); });
        Assert.Equal(0, columns[3].DefaultValue);
        Assert.Equal(false, columns[4].DefaultValue);
        Assert.Equal(2, migration.UpOperations.OfType<CreateIndexOperation>().Count());
        Assert.All(migration.UpOperations.OfType<CreateIndexOperation>(), index => Assert.True(index.IsUnique));
        var sql = db.GetService<IMigrator>().GenerateScript(previous, current, options);
        Assert.Contains("CK_ClassWaitlistNotices_Status", sql);
        Assert.Contains("[DispatchWabaId] IS NOT NULL", sql);
        Assert.Contains("[StatusMessageId] IS NOT NULL", sql);
        Assert.DoesNotContain("UPDATE [", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("DROP COLUMN", sql);
        Assert.DoesNotContain("INSERT INTO [ClassWaitlistNotices]", sql);
        Assert.Throws<NotSupportedException>(() => migration.DownOperations);
        Assert.False(db.Database.HasPendingModelChanges());
        var old = assembly.CreateMigration(assembly.Migrations[previous], db.Database.ProviderName!);
        Assert.Null(old.TargetModel.FindEntityType("DAL.ClassWaitlistNotice")!.FindProperty("DispatchWabaId"));
        var differ = db.GetService<IMigrationsModelDiffer>();
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var attendance = assembly.CreateMigration(assembly.Migrations["20261208225908_AddClassAttendance"], db.Database.ProviderName!);
        var attendanceTarget = initializer.Initialize(attendance.TargetModel, designTime: true);
        var target = initializer.Initialize(migration.TargetModel, designTime: true);
        var changes = differ.GetDifferences(target.GetRelationalModel(), attendanceTarget.GetRelationalModel());
        Assert.Equal(3, changes.Count);
        Assert.Equal("ClassAttendances", Assert.Single(changes.OfType<CreateTableOperation>()).Name);
        Assert.All(changes.OfType<CreateIndexOperation>(), index => Assert.Equal("ClassAttendances", index.Table));
    }
}
