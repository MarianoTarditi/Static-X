using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class WaitlistWhatsAppMigrationTests
{
    [Theory]
    [InlineData(MigrationsSqlGenerationOptions.Default)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions)]
    [InlineData(MigrationsSqlGenerationOptions.NoTransactions | MigrationsSqlGenerationOptions.Idempotent)]
    public void WhatsApp_OfflineMigrationIsAdditiveDigestOnlyForwardOnlyAndMatchesModel(MigrationsSqlGenerationOptions options)
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        const string current = "20261207135119_AddWaitlistWhatsAppConsent";
        var assembly = db.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        Assert.Equal(4, migration.UpOperations.Count);
        var table = Assert.IsType<CreateTableOperation>(migration.UpOperations[0]);
        Assert.Equal("WaitlistWhatsAppConsents", table.Name);
        Assert.Equal(new[] { "GymId", "AccountId" }, table.PrimaryKey!.Columns);
        Assert.Equal(new[] { "AccountId", "ChallengeDigest", "ExpiresAt", "GymId", "MembershipRevision", "SenderDigest", "StudentId", "VerifiedAt" },
            table.Columns.Select(c => c.Name).Order());
        Assert.All(table.Columns.Where(c => c.Name.EndsWith("Digest", StringComparison.Ordinal)), c =>
        {
            Assert.Equal(64, c.MaxLength);
            Assert.True(c.IsFixedLength);
        });
        Assert.Equal(2, table.ForeignKeys.Count);
        Assert.All(table.ForeignKeys, fk => Assert.Equal(ReferentialAction.Restrict, fk.OnDelete));
        Assert.Contains(table.ForeignKeys, fk => fk.PrincipalTable == "Alumnos" && fk.Columns.SequenceEqual(new[] { "GymId", "StudentId" }));
        Assert.Contains(table.ForeignKeys, fk => fk.PrincipalTable == "GymMemberships" && fk.Columns.SequenceEqual(new[] { "AccountId", "GymId" }));
        Assert.Equal(3, table.CheckConstraints.Count);
        Assert.Contains(migration.UpOperations.OfType<CreateIndexOperation>(), index => index.IsUnique &&
            index.Columns.SequenceEqual(new[] { "ChallengeDigest" }) && index.Filter == "[ChallengeDigest] IS NOT NULL");
        var sql = db.GetService<IMigrator>().GenerateScript("20261207121804_AddClassWaitlistNotices", current, options);
        Assert.Contains("CREATE TABLE [WaitlistWhatsAppConsents]", sql);
        Assert.DoesNotContain("UPDATE [", sql);
        Assert.DoesNotContain("INSERT INTO [WaitlistWhatsAppConsents]", sql);
        Assert.DoesNotContain("DROP ", sql);
        Assert.DoesNotContain("Phone", sql);
        Assert.Throws<NotSupportedException>(() => migration.DownOperations);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
}
