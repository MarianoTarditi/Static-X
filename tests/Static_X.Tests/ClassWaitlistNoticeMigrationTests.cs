using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class ClassWaitlistNoticeMigrationTests
{
    private const string Before = "20261206000000_AddClassWaitlistHolds";
    private const string Current = "20261207121804_AddClassWaitlistNotices";

    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void Notices_MigrationIsAdditiveForwardOnlyAndMatchesSnapshotOffline(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!);
        Assert.Equal(3, migration.UpOperations.Count);
        Assert.IsType<AddUniqueConstraintOperation>(migration.UpOperations[0]);
        var table = Assert.IsType<CreateTableOperation>(migration.UpOperations[1]);
        Assert.Equal("ClassWaitlistNotices", table.Name);
        Assert.Equal(new[] { "GymId", "OfferId" }, table.PrimaryKey!.Columns);
        Assert.Equal(new[] { "Attempts", "CompletedAt", "CreatedAt", "GymId", "LeaseExpiresAt", "LeaseId", "NextAttemptAt", "OfferId", "State" },
            table.Columns.Select(c => c.Name).Order());
        var fk = Assert.Single(table.ForeignKeys);
        Assert.Equal(("ClassWaitlistHolds", ReferentialAction.Restrict), (fk.PrincipalTable, fk.OnDelete));
        Assert.Equal(new[] { "GymId", "OfferId" }, fk.Columns);
        Assert.Equal(new[] { "GymId", "Id" }, fk.PrincipalColumns);
        Assert.IsType<CreateIndexOperation>(migration.UpOperations[2]);
        var sql = db.GetService<IMigrator>().GenerateScript(Before, Current, options);
        Assert.Contains("CREATE TABLE [ClassWaitlistNotices]", sql);
        Assert.Contains("PRIMARY KEY ([GymId], [OfferId])", sql);
        Assert.Contains("FOREIGN KEY ([GymId], [OfferId]) REFERENCES [ClassWaitlistHolds] ([GymId], [Id]) ON DELETE NO ACTION", sql);
        Assert.Contains("CHECK ([Attempts] >= 0 AND [Attempts] <= 3)", sql);
        Assert.Contains("CREATE INDEX [IX_ClassWaitlistNotices_GymId_State_NextAttemptAt_OfferId]", sql);
        Assert.DoesNotContain("DROP ", sql);
        Assert.DoesNotContain("INSERT INTO [ClassWaitlistNotices]", sql);
        Assert.DoesNotContain("UPDATE [", sql);
        Assert.Throws<NotSupportedException>(() => migration.DownOperations);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
