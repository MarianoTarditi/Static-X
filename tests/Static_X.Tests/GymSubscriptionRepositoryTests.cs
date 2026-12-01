using System.Data.Common;
using BLL;
using BLL.DTOs.Gyms;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionRepositoryTests
{
    [Fact]
    public async Task CommitFailure_RollsBackChargesLifecycleMembershipRevisionsAndRequest_ThenRetrySucceeds()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await f.Start();
        var previous = await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 1);
        var before = await f.Db.Set<GymSubscriptionEntry>().CountAsync();
        f.Clock.Now = f.Clock.Now.AddMonths(2);
        var request = new GymSubscriptionRequest { Action = "Suspend", Key = Guid.NewGuid() };
        var interceptor = new CommitFailure();
        await using (var failing = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite(f.Db.Database.GetDbConnection()).AddInterceptors(interceptor).Options))
        {
            var service = new GymService(new GymRepository(failing), TestMapper.Instance, f.Clock);
            await Assert.ThrowsAsync<IOException>(() => service.ExecuteSubscriptionAsync(1, "platform", true, request));
        }
        Assert.True(interceptor.Reached);
        Assert.Equal(before, await f.Db.Set<GymSubscriptionEntry>().CountAsync());
        Assert.True((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.Null((await f.Db.Set<GymSubscription>().AsNoTracking().SingleAsync()).SuspendedAtUtc);
        Assert.Equal(previous.Revision, (await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 1)).Revision);
        Assert.NotNull(await f.Service.ExecuteSubscriptionAsync(1, "platform", true, request));
        Assert.Equal(3, await f.Db.Set<GymSubscriptionEntry>().CountAsync(e => e.Kind == "Charge"));
        Assert.Single(await f.Db.Set<GymSubscriptionEntry>().Where(e => e.RequestKey == request.Key).ToArrayAsync());
    }

    [Fact]
    public async Task IndependentContexts_ReplaySameKeyAndRevisionStateWithoutDuplicateChargesOrPayment()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await f.Start();
        var request = new GymSubscriptionRequest { Action = "Payment", Key = Guid.NewGuid(), AmountCents = 2000, ReceivedAt = f.Clock.Now };
        // Prime a stale tracked state in another unit of work, then advance the winning state.
        await using var second = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(f.Db.Database.GetDbConnection()).Options);
        await second.Set<GymSubscription>().SingleAsync();
        var winner = await f.Service.ExecuteSubscriptionAsync(1, "platform", true, request);
        var service = new GymService(new GymRepository(second), TestMapper.Instance, f.Clock);
        var replay = await service.ExecuteSubscriptionAsync(1, "platform", true, request);
        Assert.Equal(winner!.Id, replay!.Id);
        Assert.Equal(8000, replay.DebtCents);
        Assert.Single(await second.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Payment").ToArrayAsync());
        Assert.Single(await second.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").ToArrayAsync());
    }

    [Fact]
    public async Task History_IsAppendOnly_AndUniqueKeysProtectPeriodsAndRequests()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        await f.Start();
        var entry = await f.Db.Set<GymSubscriptionEntry>().FirstAsync();
        entry.AmountCents++;
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Db.SaveChangesAsync());
        f.Db.ChangeTracker.Clear();
        var charge = await f.Db.Set<GymSubscriptionEntry>().AsNoTracking().SingleAsync(e => e.Kind == "Charge");
        charge.Id = Guid.NewGuid();
        f.Db.Add(charge);
        await Assert.ThrowsAsync<DbUpdateException>(() => f.Db.SaveChangesAsync());
        f.Db.ChangeTracker.Clear();
        var keyed = await f.Db.Set<GymSubscriptionEntry>().AsNoTracking().FirstAsync(e => e.RequestKey != null);
        keyed.Id = Guid.NewGuid();
        f.Db.Add(keyed);
        await Assert.ThrowsAsync<DbUpdateException>(() => f.Db.SaveChangesAsync());
        f.Db.ChangeTracker.Clear();
        Assert.Equal(3, await f.Db.Set<GymSubscriptionEntry>().CountAsync());
    }

    [Fact]
    public async Task AdministratorProjection_IsBoundedAndContainsOnlyExplicitSameGymMemberships()
    {
        await using var f = await GymSubscriptionServiceTests.Fixture.CreateAsync();
        var page = await f.Service.ListAdministratorsAsync(1, "platform", true, new GymListRequest { PageSize = 1 });
        var item = Assert.Single(page!.Items);
        Assert.Equal("admin", item.AccountId);
        Assert.Equal("admin@example.invalid", item.Email);
        Assert.True(item.EmailConfirmed && item.IsAccepted && item.IsEnabled);
        Assert.False(item.IsBlocked);
        Assert.Equal(1, page.TotalCount);
        var other = await f.Service.ListAdministratorsAsync(2, "platform", true, new GymListRequest());
        Assert.Empty(other!.Items);
        Assert.Equal(new[] { "AccountId", "Email", "EmailConfirmed", "GymId", "IsAccepted", "IsBlocked", "IsEnabled" },
            typeof(GymAdministratorResponse).GetProperties().Select(p => p.Name).Order());
    }

    private sealed class CommitFailure : DbTransactionInterceptor
    {
        public bool Reached { get; private set; }
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Reached = true;
            throw new IOException("Injected isolated transaction failure.");
        }
    }
}
