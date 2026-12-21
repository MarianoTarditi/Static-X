using System.Data.Common;
using System.Reflection;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentRosterQueryTests
{
    private static readonly DateOnly Today = new(2026, 11, 15);
    private static readonly DateTime Now = new(2026, 11, 16, 2, 59, 59, DateTimeKind.Utc);

    [Fact]
    public async Task StudentRoster_ExecutesOneFilteredCountAndOneBoundedPageInSqlite()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var commands = new RosterCommandCapture();
        await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite(connection).AddInterceptors(commands).Options);
        await db.Database.EnsureCreatedAsync();
        db.Gimnasios.AddRange(new Gym { Id = 1, Name = "Roster gym", IsEnabled = true }, new Gym { Id = 2, Name = "Other gym", IsEnabled = true });
        for (var id = 1; id <= 8; id++)
            db.Alumnos.Add(new Student { Id = id, GymId = id == 8 ? 2 : 1, FirstName = "Ana%_", LastName = "Smith", Email = $"student{id}@example.invalid", IsActive = true });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var page = await new StudentRepository(db).ListRosterAsync(1, Criteria(), default);
        Assert.Equal(7, page.TotalCount);
        Assert.Equal(new[] { 2, 3 }, page.Items.Select(row => row.Id));
        Assert.All(page.Items, item => Assert.Equal(StudentRosterAppAccessState.NoAccount, item.AppAccessState));
        Assert.Collection(commands.Commands, count =>
        {
            Assert.Contains("COUNT(*)", count);
            Assert.Contains("EXISTS", count);
            Assert.DoesNotContain("LIMIT @__p_", count);
        }, query =>
        {
            Assert.Contains("ORDER BY", query);
            Assert.Contains("OFFSET", query);
            Assert.Contains("LIMIT", query);
        });
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task StudentRoster_ProjectsFichaCreationDateAndMapsTrainer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        db.Gimnasios.Add(new Gym { Id = 1, Name = "Roster gym", IsEnabled = true });
        for (var id = 1; id <= 3; id++)
            db.Alumnos.Add(new Student { Id = id, GymId = 1, FirstName = $"Ficha{id}", LastName = "Test", Email = $"ficha{id}@example.invalid", IsActive = true });
        await db.SaveChangesAsync();
        db.Set<StudentMovement>().AddRange(
            new StudentMovement { GymId = 1, StudentId = 1, Kind = StudentMovementKind.Registration, OccurredAt = DateTimeOffset.UtcNow, BusinessDate = new DateOnly(2026, 10, 1) },
            new StudentMovement { GymId = 1, StudentId = 2, Kind = StudentMovementKind.Registration, OccurredAt = DateTimeOffset.UtcNow, BusinessDate = new DateOnly(2026, 11, 1) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var criteria = new StudentRosterQuery(null, null, null, null, Now, Today, Today.AddDays(7), 0, 10, StudentRosterSort.Student);
        var page = await new StudentRepository(db).ListRosterAsync(1, criteria, default);
        Assert.Equal(new DateOnly?[] { new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), null }, page.Items.OrderBy(row => row.Id).Select(row => row.RegisteredOn));
        Assert.All(page.Items, row => Assert.Null(row.TrainerAccountId));

        var mapped = TestMapper.Instance.Map<BLL.DTOs.Students.StudentRosterRowResponse>(new StudentRosterRow { Id = 4, TrainerAccountId = "trainer-a" });
        Assert.Equal("trainer-a", mapped.TrainerAccountId);
    }

    [Fact]
    public void StudentRoster_TranslatesItsFilteredBoundedProjectionForSqlServerOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var builders = typeof(StudentRepository).Assembly.GetType("DAL.Repositories.Implementation.StudentRosterQueries", throwOnError: true)!;
        IQueryable Build(string method, params object?[] arguments) => (IQueryable)builders.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, arguments)!;
        var rows = Build("Filtered", db, 1, Criteria(), null);
        var sql = Build("Page", rows, 1, 2, StudentRosterSort.CoverageEnd, false).ToQueryString();
        Assert.Contains("[GimnasioId] = @", sql);
        Assert.Contains("[GymId] = @", sql);
        Assert.Contains("[StudentId] =", sql);
        Assert.Contains("[VoidedAt] IS NULL", sql);
        Assert.Contains("[Sequence] DESC", sql);
        Assert.Contains("[CreatedAt] DESC", sql);
        Assert.Contains("[RevokedAt] IS NULL", sql);
        Assert.Contains("[ConsumedAt] IS NULL", sql);
        Assert.Contains("EXISTS", sql);
        Assert.Contains("OFFSET", sql);
        Assert.Contains("FETCH NEXT", sql);
        Assert.DoesNotContain("APPLY", sql);
        Assert.Contains("[TrainerAccountId]", sql);
        Assert.DoesNotContain("[SentAt]", sql);
        Assert.DoesNotContain("[ProtectedToken]", sql);
        var dueSql = Build("Filtered", db, 1, Criteria(routineReviewDue: true), null!).ToQueryString();
        Assert.Contains("[ReviewOn] IS NOT NULL", dueSql);
        Assert.Contains("[ReviewOn] <= @", dueSql);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void StudentProfile_TranslatesExactTenantAndStudentPredicatesForSqlServerOffline()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var builders = typeof(StudentRepository).Assembly.GetType("DAL.Repositories.Implementation.StudentRosterQueries", throwOnError: true)!;
        var exact = builders.GetMethod("ExactProfile", BindingFlags.Static | BindingFlags.NonPublic)!;
        var rows = (IQueryable<StudentProfileRow>)exact.Invoke(null, [db, 7, 23, Now, Today, Today.AddDays(7), null])!;
        var sql = rows.Take(2).ToQueryString();
        Assert.Matches(@"WHERE \[(\w+)\]\.(?:\[GimnasioId\] = @\w+ AND \[\1\]\.\[Id\]|\[Id\] = @\w+ AND \[\1\]\.\[GimnasioId\]) = @\w+", sql);
        Assert.Contains("TOP(", sql);
        Assert.Contains("[VoidedAt] IS NULL", sql);
        Assert.Contains("[RevokedAt] IS NULL", sql);
        Assert.Contains("[StudentTrainerAssignments]", sql);
        Assert.DoesNotContain("[StudentGymPlans]", sql);
        Assert.Contains("[StudentMovements]", sql);
        Assert.DoesNotContain("OFFSET", sql);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    private static StudentRosterQuery Criteria(bool routineReviewDue = false) => new(true, "NA%_ SMI", PaymentStatus.NoPayments, StudentRosterAppAccessState.NoAccount,
        Now, Today, Today.AddDays(7), offset: 1, pageSize: 2) { RoutineReviewDue = routineReviewDue };

    private sealed class RosterCommandCapture : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("-- StudentRoster", StringComparison.Ordinal)) Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
