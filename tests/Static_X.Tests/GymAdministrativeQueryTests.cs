using BLL;
using BLL.DTOs.Gyms;
using DAL;
using DAL.Repositories.Implementation;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using Xunit;

namespace Static_X.Tests;

public sealed class GymAdministrativeQueryTests
{
    [Fact]
    public async Task Repository_GymPages_OrderAllGymsAndRetainTotalPastEndWithoutWrites()
    {
        await using var db = await QueryDatabase.CreateAsync();
        db.Context.Gimnasios.AddRange(new Gym { Id = 30, Name = "Third" },
            new Gym { Id = 10, Name = "First" }, new Gym { Id = 20, Name = "Second" });
        await db.Context.SaveChangesAsync();
        db.BeginReadOnly();
        var repository = new GymRepository(db.Context);
        var first = await repository.ListAsync(0, 2, default);
        Assert.Equal(new[] { 10, 20 }, first.Items.Select(gym => gym.Id));
        Assert.Equal(3, first.TotalCount);
        var page = await repository.ListAsync(1, 1, default);
        Assert.Equal(20, Assert.Single(page.Items).Id);
        Assert.Equal("Second", page.Items[0].Name);
        Assert.Equal(3, page.TotalCount);
        var end = await repository.ListAsync(3, 1, default);
        Assert.Empty(end.Items);
        Assert.Equal(3, end.TotalCount);
        Assert.Empty(db.Context.ChangeTracker.Entries());
        Assert.All(db.Guard.Commands, sql => Assert.StartsWith("SELECT", sql.TrimStart(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(db.Guard.Commands, sql => sql.Contains("LIMIT", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, db.Guard.SaveAttempts);
        Assert.Equal(3, await db.Context.Gimnasios.CountAsync());
    }

    [Fact]
    public async Task Repository_GymPages_SortByWhitelistedKeysWithIdTiebreaker()
    {
        await using var db = await QueryDatabase.CreateAsync();
        db.Context.Gimnasios.AddRange(new Gym { Id = 1, Name = "Delta" }, new Gym { Id = 2, Name = "Alfa" },
            new Gym { Id = 3, Name = "Charlie" }, new Gym { Id = 4, Name = "Bravo" });
        db.Context.Set<GymSubscription>().AddRange(
            new GymSubscription { GymId = 1, MonthlyPriceCents = 500, StartedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
            new GymSubscription { GymId = 2, MonthlyPriceCents = 900, StartedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                SuspendedAtUtc = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc) },
            new GymSubscription { GymId = 3, MonthlyPriceCents = 100 });
        await db.Context.SaveChangesAsync();
        db.BeginReadOnly();
        var repository = new GymRepository(db.Context);
        async Task<int[]> Ids(GymListSort sort, bool descending, int offset = 0, int take = 10) =>
            (await repository.ListSortedAsync(offset, take, sort, descending, default)).Items.Select(gym => gym.Id).ToArray();
        Assert.Equal(new[] { 2, 4, 3, 1 }, await Ids(GymListSort.Name, false));
        Assert.Equal(new[] { 1, 3, 4, 2 }, await Ids(GymListSort.Name, true));
        Assert.Equal(new[] { 1, 3, 4, 2 }, await Ids(GymListSort.Status, false));
        Assert.Equal(new[] { 2, 3, 4, 1 }, await Ids(GymListSort.Status, true));
        Assert.Equal(new[] { 4, 3, 1, 2 }, await Ids(GymListSort.Price, false));
        Assert.Equal(new[] { 2, 1, 3, 4 }, await Ids(GymListSort.Price, true));
        Assert.Equal(new[] { 4, 3, 2, 1 }, await Ids(GymListSort.Id, true));
        Assert.Equal(new[] { 3, 1 }, await Ids(GymListSort.Price, false, 1, 2));
        Assert.Equal(4, (await repository.ListSortedAsync(0, 1, GymListSort.Price, true, default)).TotalCount);
        Assert.Equal(0, db.Guard.SaveAttempts);
    }

    [Theory]
    [InlineData("Name", null)]
    [InlineData("debt", null)]
    [InlineData("id", null)]
    [InlineData(" name", null)]
    [InlineData("name", "up")]
    [InlineData(null, "DESC")]
    public async Task Service_InvalidSortOrDirection_IsRejectedBeforeStorage(string? sort, string? direction)
    {
        var repository = new QueryRepository();
        var service = new GymService(repository, TestMapper.Instance);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => service.ListAsync(new GymDirectoryRequest { Sort = sort, Direction = direction }));
        Assert.Equal(0, repository.Calls);
        var controller = new Static_X.API.Controllers.GymRegistrationController(null!,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Static_X.API.Controllers.GymRegistrationController>.Instance, service);
        var result = await controller.ListGyms(new GymDirectoryRequest { Sort = sort, Direction = direction }, default);
        Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(null, null, 0 /* GymListSort.Id */, false)]
    [InlineData("", "asc", 0 /* GymListSort.Id */, false)]
    [InlineData(null, "desc", 0 /* GymListSort.Id */, true)]
    [InlineData("name", null, 1 /* GymListSort.Name */, false)]
    [InlineData("status", "desc", 2 /* GymListSort.Status */, true)]
    [InlineData("price", "asc", 3 /* GymListSort.Price */, false)]
    public async Task Service_WhitelistedSort_IsForwardedToRepository(string? sort, string? direction, int expectedValue, bool descending)
    {
        var expected = (GymListSort)expectedValue;
        var repository = new QueryRepository();
        var service = new GymService(repository, TestMapper.Instance);
        var page = await service.ListAsync(new GymDirectoryRequest { Sort = sort, Direction = direction });
        Assert.Single(page.Items);
        Assert.Equal((expected, descending), (repository.Sort, repository.Descending));
    }

    private sealed class QueryRepository : IGymRepository
    {
        public Task<GymLogo?> ReadLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task WriteLogoAsync(int gymId, string actorId, Guid revision, GymLogo? replacement, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Gym> ReadProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Gym> WriteProfileAsync(int gymId, string actorId, Guid revision, Gym settings, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<GymAdministratorPage?> ListAdministratorsAsync(int gymId, string actorId, int offset, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<GymSubscriptionSnapshot?> ReadSubscriptionAsync(int gymId, string actorId, int offset, int pageSize, int paymentYear, CancellationToken ct) => throw new NotSupportedException();
        public Task<GymSubscriptionEntry?> CommitSubscriptionAsync(int gymId, string actorId, Guid requestKey, Func<GymSubscriptionSnapshot, GymSubscriptionCommit> calculate, CancellationToken ct) => throw new NotSupportedException();
        public int Calls { get; private set; }
        public int GymId { get; private set; }
        public int Offset { get; private set; }
        public int PageSize { get; private set; }
        public CancellationToken Token { get; private set; }
        public bool Missing { get; set; }
        public bool Empty { get; set; }
        public bool CancelAlways { get; set; }

        public Task<Gym> AddAsync(Gym gym, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<GymPage> ListAsync(int offset, int pageSize, CancellationToken cancellationToken)
        {
            Record(0, offset, pageSize, cancellationToken);
            return Task.FromResult(new GymPage(Empty ? [] : [new Gym { Id = 29, Name = "Persisted gym" }], 42));
        }

        public GymListSort Sort { get; private set; } = GymListSort.Id;
        public bool Descending { get; private set; }

        public Task<GymPage> ListSortedAsync(int offset, int pageSize, GymListSort sort, bool descending, CancellationToken cancellationToken)
        {
            Sort = sort;
            Descending = descending;
            return ListAsync(offset, pageSize, cancellationToken);
        }

        private void Record(int gymId, int offset, int pageSize, CancellationToken token)
        {
            Calls++;
            GymId = gymId;
            Offset = offset;
            PageSize = pageSize;
            Token = token;
            if (CancelAlways) throw new OperationCanceledException(token);
            token.ThrowIfCancellationRequested();
        }
    }

    private sealed class QueryDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public StaticXDbContext Context { get; }
        public ReadGuard Guard { get; }

        private QueryDatabase(SqliteConnection connection, StaticXDbContext context, ReadGuard guard)
        {
            this.connection = connection;
            Context = context;
            Guard = guard;
        }

        public static async Task<QueryDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var guard = new ReadGuard();
            var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
                .UseSqlite(connection).AddInterceptors(guard).Options);
            await context.Database.EnsureCreatedAsync();
            return new QueryDatabase(connection, context, guard);
        }

        public void BeginReadOnly()
        {
            Context.ChangeTracker.Clear();
            Guard.Commands.Clear();
            Guard.ReadOnly = true;
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class ReadGuard : SaveChangesInterceptor, IDbCommandInterceptor
    {
        public bool ReadOnly { get; set; }
        public int SaveAttempts { get; private set; }
        public List<string> Commands { get; } = [];

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (ReadOnly) { SaveAttempts++; throw new InvalidOperationException("Queries must not save."); }
            return base.SavingChanges(eventData, result);
        }

        public InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            if (ReadOnly) throw new InvalidOperationException("Queries must not execute writes.");
            return result;
        }

        public ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (ReadOnly) throw new InvalidOperationException("Queries must not execute writes.");
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (ReadOnly) { SaveAttempts++; throw new InvalidOperationException("Queries must not save."); }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        public ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (ReadOnly) Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
