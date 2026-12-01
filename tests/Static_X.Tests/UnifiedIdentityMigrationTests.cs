using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class UnifiedIdentityMigrationTests
{
    [Fact]
    public void Preflight_RefusesLegacyDataBeforeSchemaChanges()
    {
        using var db = SqlServerModel();
        var migration = Migration(db);
        var operations = migration.UpOperations;
        var guard = Assert.IsType<SqlOperation>(operations[0]);
        Assert.StartsWith("IF EXISTS (SELECT 1 FROM [AspNetUsers] WITH (TABLOCKX, HOLDLOCK))", guard.Sql);
        Assert.Equal(9, guard.Sql.Split("OR EXISTS", StringSplitOptions.None).Length - 1);
        foreach (var table in new[] { "AspNetUsers", "ActivationInvitations", "ActivationOutbox", "ProvisioningRequests",
            "TenantInvitationRequests", "PasswordRecoveryOutbox", "Payments", "GymPassPrices", "StudentRoutines" })
            Assert.Contains($"EXISTS (SELECT 1 FROM [{table}] WITH (TABLOCKX, HOLDLOCK))", guard.Sql);
        Assert.Contains("EXISTS (SELECT 1 FROM [Alumnos] WITH (TABLOCKX, HOLDLOCK) WHERE [AccountId] IS NOT NULL)", guard.Sql);
        Assert.Contains("THROW 51000", guard.Sql);
        Assert.Contains("separately authorized", guard.Sql);
        Assert.False(guard.SuppressTransaction);
        Assert.DoesNotContain(operations, operation => operation is DeleteDataOperation or UpdateDataOperation or InsertDataOperation);
        Assert.DoesNotContain("DELETE ", guard.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UPDATE ", guard.Sql, StringComparison.OrdinalIgnoreCase);

        var target = db.GetService<IModelRuntimeInitializer>().Initialize(migration.TargetModel, designTime: true);
        var commands = db.GetService<IMigrationsSqlGenerator>().Generate(operations, target);
        var sql = string.Join(Environment.NewLine, commands.Select(c => c.CommandText));
        Assert.Contains("THROW 51000", sql);
        Assert.Contains("ALTER TABLE [Gimnasios]", sql);
        Assert.Contains("CREATE TABLE [GymMemberships]", sql);
        Assert.Contains("PRIMARY KEY NONCLUSTERED", sql);
        Assert.True(sql.IndexOf("THROW 51000", StringComparison.Ordinal) < sql.IndexOf("ALTER TABLE", StringComparison.Ordinal));
        Assert.True(sql.IndexOf("THROW 51000", StringComparison.Ordinal) < sql.IndexOf("CREATE TABLE [GymMemberships]", StringComparison.Ordinal));
    }

    [Fact]
    public void Migration_AddsGuardedGlobalIdentityMembershipAndOwnershipAcceptanceWithoutRewritingRows()
    {
        using var db = SqlServerModel();
        var operations = Migration(db).UpOperations;
        Assert.Equal(16, operations.Count);
        Assert.IsType<SqlOperation>(operations[0]);
        Assert.Equal(new[] { "ActivationInvitations.RequiresOwnershipAcceptance", "AspNetUsers.IsPlatformAdministrator", "Gimnasios.IsEnabled" },
            operations.OfType<AddColumnOperation>().Select(c => c.Table + "." + c.Name).Order());
        var email = Assert.Single(operations.OfType<CreateIndexOperation>(), i => i.Name == "EmailIndex");
        Assert.True(email.IsUnique);
        Assert.Equal(new[] { "NormalizedEmail" }, email.Columns);
        var links = Assert.Single(operations.OfType<CreateIndexOperation>(), i => i.Name == "IX_Alumnos_GimnasioId_AccountId");
        Assert.True(links.IsUnique);
        Assert.Equal(new[] { "GimnasioId", "AccountId" }, links.Columns);
        var table = Assert.Single(operations.OfType<CreateTableOperation>());
        Assert.Equal("GymMemberships", table.Name);
        Assert.Equal(new[] { "AccountId", "GymId" }, table.PrimaryKey!.Columns);
        Assert.Equal(false, table.PrimaryKey.FindAnnotation("SqlServer:Clustered")!.Value);
        Assert.All(table.ForeignKeys, foreignKey => Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDelete));
        Assert.Equal(new[] { "AspNetUsers", "Gimnasios" }, table.ForeignKeys.Select(f => f.PrincipalTable).Order());
        var column = Assert.Single(operations.OfType<AddColumnOperation>(), c => c.Table == "Gimnasios");
        Assert.Equal("Gimnasios", column.Table);
        Assert.Equal("IsEnabled", column.Name);
        Assert.Equal(true, column.DefaultValue);
        Assert.False(column.IsNullable);
        Assert.DoesNotContain(operations, operation => operation is DropColumnOperation or DropTableOperation or AlterColumnOperation);
        Assert.Equal(new[] { "AccountId", "GymId", "IsAccepted", "IsBlocked", "IsEnabled", "Revision", "Role", "StudentAccessSuspended" },
            table.Columns.Select(c => c.Name).Order());
    }

    [Fact]
    public void Rollback_RefusesPersistedMembershipsOrDisabledGymsBeforeDroppingState()
    {
        using var db = SqlServerModel();
        var operations = Migration(db).DownOperations;
        var guard = Assert.IsType<SqlOperation>(operations[0]);
        Assert.Equal(15, operations.Count);
        Assert.StartsWith("IF EXISTS (SELECT 1 FROM [GymMemberships] WITH (TABLOCKX, HOLDLOCK))", guard.Sql);
        Assert.Equal(3, guard.Sql.Split("OR EXISTS", StringSplitOptions.None).Length - 1);
        Assert.Contains("EXISTS (SELECT 1 FROM [AspNetUsers] WITH (TABLOCKX, HOLDLOCK))", guard.Sql);
        Assert.Contains("EXISTS (SELECT 1 FROM [GymMemberships] WITH (TABLOCKX, HOLDLOCK))", guard.Sql);
        Assert.Contains("EXISTS (SELECT 1 FROM [Gimnasios] WITH (TABLOCKX, HOLDLOCK) WHERE [IsEnabled] = 0)", guard.Sql);
        Assert.Contains("THROW 51001", guard.Sql);
        Assert.False(guard.SuppressTransaction);
        Assert.Single(operations.OfType<DropTableOperation>());
        Assert.Equal(3, operations.OfType<DropColumnOperation>().Count());
    }

    [Fact]
    public void MembershipModel_PreservesOwnershipAndRevisionConcurrencyWithoutPendingChanges()
    {
        using var db = SqlServerModel();
        var model = db.GetService<IDesignTimeModel>().Model;
        var membership = model.FindEntityType(typeof(GymMembership))!;
        Assert.Same(typeof(Account).Assembly, typeof(GymMembership).Assembly);
        Assert.Equal("GymMemberships", membership.GetTableName());
        Assert.True(membership.FindProperty(nameof(GymMembership.Revision))!.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.Never, membership.FindProperty(nameof(GymMembership.Revision))!.ValueGenerated);
        Assert.Equal(4, membership.GetCheckConstraints().Count());
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static StaticXDbContext SqlServerModel() => new(new DbContextOptionsBuilder<StaticXDbContext>()
        .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);

    private static Migration Migration(StaticXDbContext db)
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var type = Assert.Single(assembly.Migrations, m => m.Key.EndsWith("_AddUnifiedIdentityMemberships", StringComparison.Ordinal));
        return assembly.CreateMigration(type.Value, db.Database.ProviderName!);
    }
}
