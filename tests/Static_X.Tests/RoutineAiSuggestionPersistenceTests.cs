using DAL;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Static_X.Tests;

public sealed class RoutineAiSuggestionPersistenceTests
{
    [Theory]
    [InlineData("state")]
    [InlineData("resolution")]
    [InlineData("revision")]
    [InlineData("tokens")]
    [InlineData("tenant")]
    public async Task Storage_RejectsInvalidLifecycleTokensAndCrossTenantStudent(string invalid)
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = await fixture.GenerateAsync();
        await using var db = fixture.Open();
        var row = await db.Set<RoutineAiSuggestion>().SingleAsync();
        if (invalid == "state") row.State = (RoutineAiSuggestionState)99;
        if (invalid == "resolution") row.ResolvedAt = DateTimeOffset.UnixEpoch;
        if (invalid == "revision") row.AppliedRoutineRevision = Guid.NewGuid();
        if (invalid == "tokens") row.InputTokens = -1;
        if (invalid == "tenant") row.StudentId = 3;
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(invalid == "tenant" ? 787 : 275, Assert.IsType<SqliteException>(error.InnerException).SqliteExtendedErrorCode);
        await using var verify = fixture.Open();
        var saved = await verify.Set<RoutineAiSuggestion>().SingleAsync();
        Assert.Equal(id, saved.Id);
        Assert.Equal(RoutineAiSuggestionState.Generated, saved.State);
        Assert.Null(saved.ResolvedAt);
        Assert.Null(saved.AppliedRoutineRevision);
        Assert.Null(saved.InputTokens);
        Assert.Equal(1, saved.StudentId);
    }

    [Fact]
    public void Migration_AddsOnlySuggestionStorageAndMatchesSqlServerModelOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = db.GetService<IMigrationsAssembly>();
        var current = assembly.Migrations.Keys.Single(id => id.EndsWith("_AddRoutineAiSuggestions", StringComparison.Ordinal));
        var previous = assembly.Migrations.Keys.TakeWhile(id => id != current).Last();
        var migration = assembly.CreateMigration(assembly.Migrations[current], db.Database.ProviderName!);
        var table = Assert.Single(migration.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("RoutineAiSuggestions", table.Name);
        Assert.Contains(table.ForeignKeys, key => key.PrincipalTable == "Alumnos" && key.Columns.SequenceEqual(["GymId", "StudentId"]));
        Assert.Contains(table.ForeignKeys, key => key.PrincipalTable == "GymMemberships" && key.Columns.SequenceEqual(["RequestedById", "GymId"]));
        Assert.Contains(migration.UpOperations.OfType<CreateIndexOperation>(), index =>
            index.Columns.SequenceEqual(["GymId", "StudentId", "CreatedAt"]));
        Assert.All(migration.UpOperations, operation => Assert.True(operation is CreateTableOperation or CreateIndexOperation));
        var initializer = db.GetService<IModelRuntimeInitializer>();
        var predecessor = assembly.CreateMigration(assembly.Migrations[previous], db.Database.ProviderName!);
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(
            initializer.Initialize(predecessor.TargetModel).GetRelationalModel(),
            initializer.Initialize(migration.TargetModel).GetRelationalModel());
        Assert.Equal(migration.UpOperations.Select(op => op.GetType()), differences.Select(op => op.GetType()));
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(previous, current);
        Assert.Contains("CREATE TABLE [RoutineAiSuggestions]", sql);
        Assert.DoesNotContain("ALTER TABLE", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        var rollback = db.GetService<IMigrator>().GenerateScript(current, previous);
        Assert.True(rollback.IndexOf("THROW 51000", StringComparison.Ordinal) < rollback.IndexOf("DROP TABLE", StringComparison.Ordinal));
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    private static RoutineAiSuggestion Suggestion() => new RoutineAiSuggestion
    {
        Id = Guid.NewGuid(), BriefJson = "{}", DraftJson = "{\"draft\":true}", Generator = "template"
    };

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        private readonly string? path;
        private Fixture(SqliteConnection connection, string? path) { this.connection = connection; this.path = path; }
        public StaticXDbContext Open() => new(path is null
            ? new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options
            : new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection.ConnectionString).Options);
        public static async Task<Fixture> CreateAsync(bool fileBacked = false)
        {
            var path = fileBacked ? Path.Combine(Path.GetTempPath(), $"static-x-ai-{Guid.NewGuid():N}.db") : null;
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path ?? ":memory:", ForeignKeys = true, Pooling = false, DefaultTimeout = 10 }.ToString());
            await connection.OpenAsync();
            var fixture = new Fixture(connection, path);
            await using var db = fixture.Open();
            await db.Database.EnsureCreatedAsync();
            db.Gimnasios.Add(new Gym { Id = 1, Name = "Gym" });
            db.Gimnasios.Add(new Gym { Id = 2, Name = "Other gym" });
            db.Users.Add(new IdentityAccount { Id = "trainer", Email = "trainer@example.invalid",
                NormalizedEmail = "TRAINER@EXAMPLE.INVALID", IsEnabled = true, EmailConfirmed = true });
            db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "trainer", Role = AccountRole.Trainer,
                IsAccepted = true, IsEnabled = true });
            db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "trainer", Role = AccountRole.Trainer,
                IsAccepted = true, IsEnabled = true });
            db.Alumnos.Add(new Student { Id = 1, GymId = 1, FirstName = "Test", LastName = "Student", Email = "student@example.invalid" });
            db.Alumnos.Add(new Student { Id = 2, GymId = 1, FirstName = "Other", LastName = "Student", Email = "other@example.invalid" });
            db.Alumnos.Add(new Student { Id = 3, GymId = 2, FirstName = "Tenant", LastName = "Student", Email = "tenant@example.invalid" });
            db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 1, TrainerAccountId = "trainer" });
            db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 2, TrainerAccountId = "trainer" });
            db.Add(new StudentTrainerAssignment { GymId = 2, StudentId = 3, TrainerAccountId = "trainer" });
            await db.SaveChangesAsync();
            return fixture;
        }
        public async Task<Guid> GenerateAsync()
        {
            await using var db = Open();
            var suggestion = Suggestion();
            suggestion.GymId = 1;
            suggestion.StudentId = 1;
            suggestion.RequestedById = "trainer";
            suggestion.State = RoutineAiSuggestionState.Generated;
            suggestion.CreatedAt = DateTimeOffset.UnixEpoch;
            db.Add(suggestion);
            await db.SaveChangesAsync();
            return suggestion.Id;
        }
        public async ValueTask DisposeAsync()
        {
            await connection.DisposeAsync();
            if (path is not null) File.Delete(path);
        }
    }
}
