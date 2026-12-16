using DAL;
using DAL.Repositories.Implementation;
using DAL.Repositories.Models;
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
    [Fact]
    public async Task GeneratedAndDiscarded_LeavePublicationAndProgressUntouched_AndCannotBeReused()
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid revision;
        await using (var db = fixture.Open())
        {
            revision = (await PublishAsync(db)).Routine!.Revision;
            db.Add(new StudentExerciseCompletion { StudentId = 1, RoutineRevision = revision,
                BusinessDate = new DateOnly(2026, 12, 15), DayPosition = 0, ExercisePosition = 0 });
            await db.SaveChangesAsync();
        }
        var id = await fixture.GenerateAsync();
        await using (var db = fixture.Open())
        {
            var repository = new RoutineAiSuggestionRepository(db);
            Assert.Equal(revision, (await db.StudentRoutines.AsNoTracking().SingleAsync()).Revision);
            Assert.Equal(revision, (await db.Set<StudentExerciseCompletion>().SingleAsync()).RoutineRevision);
            var generated = await repository.FindAsync(1, "trainer", 1, id, default);
            Assert.NotNull(generated);
            Assert.Equal(RoutineAiSuggestionState.Generated, generated.State);
            Assert.Equal("{}", generated.BriefJson);
            Assert.Equal("{\"draft\":true}", generated.DraftJson);
            Assert.Null(generated.ResolvedAt);
            Assert.Null(generated.AppliedRoutineRevision);
            Assert.Equal(RoutineAiSuggestionWriteOutcome.Discarded,
                await repository.DiscardAsync(1, "trainer", 1, id, default));
            Assert.Equal(RoutineAiSuggestionWriteOutcome.Closed,
                await repository.DiscardAsync(1, "trainer", 1, id, default));
            Assert.Equal(RoutineWriteOutcome.SuggestionClosed, (await PublishAsync(db, revision, id)).Outcome);
        }
        await using var verify = fixture.Open();
        var saved = await verify.Set<RoutineAiSuggestion>().SingleAsync();
        Assert.Equal(RoutineAiSuggestionState.Discarded, saved.State);
        Assert.NotNull(saved.ResolvedAt);
        Assert.Null(saved.AppliedRoutineRevision);
        Assert.Equal(revision, (await verify.StudentRoutines.SingleAsync()).Revision);
        Assert.Equal(revision, (await verify.Set<StudentExerciseCompletion>().SingleAsync()).RoutineRevision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Apply_PublishesReviewedContentAndRevisionAtomically_AndRejectsClosed(bool replace)
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid? revision = null;
        if (replace)
        {
            await using var setup = fixture.Open();
            revision = (await PublishAsync(setup)).Routine!.Revision;
        }
        var id = await fixture.GenerateAsync();
        await using (var db = fixture.Open())
        {
            var result = await PublishAsync(db, revision, id);
            Assert.Equal(RoutineWriteOutcome.Published, result.Outcome);
            Assert.NotEqual(revision, result.Routine!.Revision);
            Assert.Equal(RoutineWriteOutcome.SuggestionClosed, (await PublishAsync(db, result.Routine.Revision, id)).Outcome);
            Assert.Equal(RoutineAiSuggestionWriteOutcome.Closed,
                await new RoutineAiSuggestionRepository(db).DiscardAsync(1, "trainer", 1, id, default));
        }
        await using var verify = fixture.Open();
        var suggestion = await verify.Set<RoutineAiSuggestion>().SingleAsync();
        var routine = await verify.StudentRoutines.SingleAsync();
        Assert.Equal("Reviewed", routine.Title);
        Assert.Equal(RoutineAiSuggestionState.Applied, suggestion.State);
        Assert.Equal(routine.Revision, suggestion.AppliedRoutineRevision);
        Assert.NotNull(suggestion.ResolvedAt);
        Assert.Equal("Reviewed exercise", (await verify.Set<StudentRoutineExercise>().SingleAsync()).Name);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("video")]
    [InlineData("insert")]
    public async Task FailedPublication_PreservesGeneratedSuggestionAndExistingRoutine(string failure)
    {
        await using var fixture = await Fixture.CreateAsync();
        Guid revision;
        await using (var db = fixture.Open()) revision = (await PublishAsync(db)).Routine!.Revision;
        var id = await fixture.GenerateAsync();
        await using (var db = fixture.Open())
        {
            if (failure == "insert")
                await Assert.ThrowsAsync<DbUpdateException>(() => PublishAsync(db, revision, id, invalidSets: true, name: "Failed exercise"));
            else
            {
                var result = await PublishAsync(db, failure == "revision" ? Guid.NewGuid() : revision, id,
                    videoId: failure == "video" ? Guid.NewGuid() : null, name: "Failed exercise");
                Assert.Equal(failure == "revision" ? RoutineWriteOutcome.RevisionConflict : RoutineWriteOutcome.VideoUnavailable, result.Outcome);
            }
        }
        await using var verify = fixture.Open();
        var saved = await verify.Set<RoutineAiSuggestion>().SingleAsync();
        Assert.Equal(RoutineAiSuggestionState.Generated, saved.State);
        Assert.Null(saved.ResolvedAt);
        Assert.Null(saved.AppliedRoutineRevision);
        Assert.Equal(revision, (await verify.StudentRoutines.SingleAsync()).Revision);
        Assert.Equal("Reviewed exercise", (await verify.Set<StudentRoutineExercise>().SingleAsync()).Name);
    }

    [Theory]
    [InlineData("requester")]
    [InlineData("student")]
    [InlineData("gym")]
    [InlineData("assignment")]
    [InlineData("membership")]
    [InlineData("disabledGym")]
    [InlineData("person")]
    [InlineData("blocked")]
    [InlineData("missing")]
    public async Task Scope_IsRevalidatedForReadInsertDiscardAndApply(string change)
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = await fixture.GenerateAsync();
        await using var db = fixture.Open();
        if (change == "assignment") await db.Set<StudentTrainerAssignment>().ExecuteDeleteAsync();
        if (change == "requester")
        {
            db.Users.Add(new IdentityAccount { Id = "other", Email = "other@example.invalid",
                NormalizedEmail = "OTHER@EXAMPLE.INVALID", IsEnabled = true, EmailConfirmed = true });
            db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "other", Role = AccountRole.Trainer,
                IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
            await db.Set<StudentTrainerAssignment>().Where(a => a.StudentId == 1)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.TrainerAccountId, "other"));
        }
        if (change == "disabledGym") await db.Gimnasios.ExecuteUpdateAsync(s => s.SetProperty(g => g.IsEnabled, false));
        if (change == "person") await db.Users.ExecuteUpdateAsync(s => s.SetProperty(p => p.IsEnabled, false));
        if (change == "blocked") await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsBlocked, true));
        var gym = change == "gym" ? 2 : 1;
        var student = change == "gym" ? 3 : change == "student" ? 2 : 1;
        var actor = change == "requester" ? "other" : "trainer";
        Guid? membership = change == "membership" ? Guid.NewGuid() : null;
        var targetId = change == "missing" ? Guid.NewGuid() : id;
        var repository = new RoutineAiSuggestionRepository(db);
        Assert.Null(await repository.FindAsync(gym, actor, student, targetId, default, membership));
        Assert.Equal(RoutineAiSuggestionWriteOutcome.NotFound,
            await repository.DiscardAsync(gym, actor, student, targetId, default, membership));
        var result = await new RoutineRepository(db).PublishAsync(gym, actor,
            new StudentRoutine { StudentId = student }, null, default, membership, targetId);
        Assert.Equal(change is "membership" or "disabledGym" or "person" or "blocked" ? RoutineWriteOutcome.Forbidden : RoutineWriteOutcome.NotFound, result.Outcome);
        if (change is "assignment" or "membership" or "disabledGym" or "person" or "blocked")
            Assert.Equal(RoutineAiSuggestionWriteOutcome.NotFound,
                await repository.InsertGeneratedAsync(gym, actor, student, Suggestion(), default, membership));
        Assert.Equal(RoutineAiSuggestionState.Generated,
            (await db.Set<RoutineAiSuggestion>().AsNoTracking().SingleAsync()).State);
        Assert.Empty(await db.StudentRoutines.ToArrayAsync());
    }

    [Fact]
    public async Task Insert_UsesTrustedScopeAndClock_AndIgnoresPayloadLifecycle()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Open();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(now);
        var repository = new RoutineAiSuggestionRepository(db, clock);
        var input = Suggestion();
        input.GymId = 2;
        input.StudentId = 3;
        input.RequestedById = "untrusted";
        input.State = RoutineAiSuggestionState.Applied;
        input.CreatedAt = DateTimeOffset.UnixEpoch;
        input.ResolvedAt = DateTimeOffset.UnixEpoch;
        input.AppliedRoutineRevision = Guid.NewGuid();
        input.Model = "test-model";
        input.InputTokens = 12;
        input.OutputTokens = 24;
        Assert.Equal(RoutineAiSuggestionWriteOutcome.NotFound,
            await repository.InsertGeneratedAsync(1, "trainer", 999, input, default));
        Assert.Equal(RoutineAiSuggestionWriteOutcome.Stored,
            await repository.InsertGeneratedAsync(1, "trainer", 1, input, default));
        var saved = await repository.FindAsync(1, "trainer", 1, input.Id, default);
        Assert.NotNull(saved);
        Assert.Equal((1, 1, "trainer", now, RoutineAiSuggestionState.Generated),
            (saved.GymId, saved.StudentId, saved.RequestedById, saved.CreatedAt, saved.State));
        Assert.Equal(("template", "test-model", 12, 24), (saved.Generator, saved.Model, saved.InputTokens, saved.OutputTokens));
        Assert.Null(saved.ResolvedAt);
        Assert.Null(saved.AppliedRoutineRevision);
        Assert.Equal(RoutineAiSuggestionWriteOutcome.Discarded,
            await repository.DiscardAsync(1, "trainer", 1, input.Id, default));
        Assert.Equal(now, (await repository.FindAsync(1, "trainer", 1, input.Id, default))!.ResolvedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompetingTransitions_OnlyOneClosesSuggestion(bool bothApply)
    {
        await using var fixture = await Fixture.CreateAsync(fileBacked: true);
        var id = await fixture.GenerateAsync();
        using var start = new Barrier(2);
        var attempts = Enumerable.Range(0, 2).Select(index => Task.Run(async () =>
        {
            await using var db = fixture.Open();
            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(10)));
            if (bothApply || index == 0)
                return (await PublishAsync(db, suggestionId: id)).Outcome == RoutineWriteOutcome.Published;
            return await new RoutineAiSuggestionRepository(db).DiscardAsync(1, "trainer", 1, id, default)
                == RoutineAiSuggestionWriteOutcome.Discarded;
        }));
        Assert.Single(await Task.WhenAll(attempts), succeeded => succeeded);
        await using var verify = fixture.Open();
        var suggestion = await verify.Set<RoutineAiSuggestion>().SingleAsync();
        Assert.NotNull(suggestion.ResolvedAt);
        var routine = await verify.StudentRoutines.SingleOrDefaultAsync();
        if (suggestion.State == RoutineAiSuggestionState.Applied)
        {
            Assert.NotNull(routine);
            Assert.Equal(routine.Revision, suggestion.AppliedRoutineRevision);
        }
        else
        {
            Assert.False(bothApply);
            Assert.Equal(RoutineAiSuggestionState.Discarded, suggestion.State);
            Assert.Null(suggestion.AppliedRoutineRevision);
            Assert.Null(routine);
        }
    }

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

    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset now;
        public FixedClock(DateTimeOffset now) { this.now = now; }
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static Task<RoutineWriteResult> PublishAsync(StaticXDbContext db, Guid? revision = null, Guid? suggestionId = null,
        bool invalidSets = false, Guid? videoId = null, string name = "Reviewed exercise") => new RoutineRepository(db).PublishAsync(1, "trainer", new StudentRoutine
        {
            StudentId = 1, Title = "Reviewed", Days = [new StudentRoutineDay { StudentId = 1,
                Exercises = [new StudentRoutineExercise { StudentId = 1, Name = name,
                    Sets = invalidSets ? 0 : 2, Repetitions = 8, VideoId = videoId }] }]
        }, revision, default, aiSuggestionId: suggestionId);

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
            Assert.Equal(RoutineAiSuggestionWriteOutcome.Stored,
                await new RoutineAiSuggestionRepository(db).InsertGeneratedAsync(1, "trainer", 1, suggestion, default));
            return suggestion.Id;
        }
        public async ValueTask DisposeAsync()
        {
            await connection.DisposeAsync();
            if (path is not null) File.Delete(path);
        }
    }
}
