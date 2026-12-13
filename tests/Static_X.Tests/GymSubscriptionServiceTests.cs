using BLL;
using BLL.DTOs.Gyms;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionServiceTests
{
    [Fact]
    public async Task Pending_IsNonbillable_AndEnableRequiresAdmittedAdministratorAndPositivePrice()
    {
        await using var fixture = await Fixture.CreateAsync(false);
        var pending = await fixture.Read();
        Assert.Equal("Pending", pending.Status);
        Assert.False(pending.HasAdmittedAdministrator);
        Assert.Null(pending.EstimatedInitialPeriodStart);
        Assert.Equal(0, pending.DebtCents);
        Assert.Empty(pending.Items);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Apply("Enable"));
        await using var admittedWithoutPrice = await Fixture.CreateAsync();
        Assert.Null((await admittedWithoutPrice.Read()).EstimatedInitialPeriodEnd);
        await Assert.ThrowsAsync<InvalidOperationException>(() => admittedWithoutPrice.Apply("Enable"));
        await fixture.Apply("Price", 10000);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Apply("Enable"));
        Assert.Empty(await fixture.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").ToArrayAsync());
        await fixture.Db.GymMemberships.Where(m => m.GymId == 1).ExecuteUpdateAsync(s => s.SetProperty(m => m.IsAccepted, true).SetProperty(m => m.IsEnabled, true));
        fixture.Db.ChangeTracker.Clear();
        fixture.Clock.Now = new DateTimeOffset(2028, 1, 31, 23, 30, 0, TimeSpan.Zero);
        var preview = await fixture.Read();
        Assert.True(preview.HasAdmittedAdministrator);
        Assert.Equal(10000, preview.MonthlyPriceCents);
        Assert.Equal(0, preview.DebtCents);
        Assert.Equal(fixture.Clock.Now, preview.EstimatedInitialPeriodStart);
        Assert.Equal(new DateTimeOffset(2028, 2, 29, 23, 30, 0, TimeSpan.Zero), preview.EstimatedInitialPeriodEnd);
        Assert.False(await fixture.Db.Set<GymSubscriptionEntry>().AnyAsync(e => e.Kind == "Charge"));
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(10);
        await fixture.Apply("Enable");
        Assert.True((await fixture.Db.Gimnasios.FindAsync(1))!.IsEnabled);
        var enabled = await fixture.Read();
        Assert.Equal(10000, enabled.DebtCents);
        Assert.Null(enabled.EstimatedInitialPeriodEnd);
        var charge = Assert.Single(await fixture.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").ToArrayAsync());
        Assert.Equal(fixture.Clock.Now.UtcDateTime, charge.PeriodStartUtc);
        Assert.Equal(preview.EstimatedInitialPeriodEnd!.Value.AddMinutes(10).UtcDateTime, charge.PeriodEndUtc);
    }

    [Fact]
    public async Task PriceChanges_AreProspective_AccruedDebtNeverAutomaticallySuspends()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        f.Clock.Now = f.Clock.Now.AddMonths(1);
        await f.Apply("Price", 20000);
        var charges = await f.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").OrderBy(e => e.PeriodSequence).ToArrayAsync();
        Assert.Equal(new long[] { 10000, 10000 }, charges.Select(e => e.AmountCents));
        f.Clock.Now = new DateTimeOffset(2024, 3, 31, 12, 0, 0, TimeSpan.Zero);
        var response = await f.Read();
        Assert.Equal(40000, response.DebtCents);
        Assert.Equal("Operational", response.Status);
        Assert.True((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.Equal(2, await f.Db.Set<GymSubscriptionEntry>().CountAsync(e => e.Kind == "Charge"));
    }

    [Fact]
    public async Task Payment_PartialReplayReturnsOriginal_ChangedPayloadConflicts_OverpaymentRollsBackAccrual()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        var key = Guid.NewGuid();
        var received = f.Clock.Now.AddDays(-10);
        var paid = await f.Apply("Payment", 3500, key, received);
        Assert.Equal(6500, paid!.DebtCents);
        f.Clock.Now = f.Clock.Now.AddMonths(1);
        var replay = await f.Apply("Payment", 3500, key, received);
        Assert.Equal(paid.Id, replay!.Id);
        Assert.Equal(6500, replay.DebtCents);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Apply("Payment", 3501, key, received));
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Apply("Payment", 20000));
        Assert.Equal(1, await f.Db.Set<GymSubscriptionEntry>().CountAsync(e => e.Kind == "Charge"));
        Assert.Equal(1, await f.Db.Set<GymSubscriptionEntry>().CountAsync(e => e.Kind == "Payment"));
        Assert.Equal(1, (await f.Db.Set<GymSubscription>().AsNoTracking().SingleAsync()).NextSequence);
        Assert.Equal(16500, (await f.Read()).DebtCents);
        await f.Apply("Payment", 16500);
        Assert.Equal(0, (await f.Read()).DebtCents);
    }

    [Fact]
    public async Task RepeatedPauseResume_PreservesRemainingTimeDebtHistoryAndOtherMemberships()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        var original = await f.Db.Set<GymSubscriptionEntry>().AsNoTracking().SingleAsync(e => e.Kind == "Charge");
        var membership = await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 1);
        var other = await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 2);
        var person = await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == "admin");
        f.Clock.Now = f.Clock.Now.AddDays(10);
        var suspendedAt = f.Clock.Now;
        await f.Apply("Suspend");
        var revoked = await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 1);
        Assert.NotEqual(membership.Revision, revoked.Revision);
        Assert.Equal(membership.IsEnabled, revoked.IsEnabled);
        Assert.Equal(membership.IsAccepted, revoked.IsAccepted);
        f.Clock.Now = f.Clock.Now.AddDays(50);
        await f.Apply("Suspend");
        Assert.Equal(revoked.Revision, (await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 1)).Revision);
        var paused = (await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { Page = 3, PageSize = 1 }))!;
        Assert.DoesNotContain(paused.Items, entry => entry.Kind == "Suspend");
        Assert.Equal(10000, paused.DebtCents);
        Assert.Equal(suspendedAt, paused.SuspendedAt);
        Assert.Equal("platform", paused.SuspensionActorId);
        Assert.Equal(50, paused.PausedDays);
        Assert.Equal(new DateTimeOffset(original.PeriodEndUtc!.Value, TimeSpan.Zero).AddDays(50), paused.EstimatedResumedPeriodEnd);
        await f.Apply("Resume");
        await f.Apply("Resume");
        var response = await f.Read();
        Assert.Null(response.SuspendedAt);
        Assert.Null(response.EstimatedResumedPeriodEnd);
        Assert.Equal(new DateTimeOffset(original.PeriodEndUtc!.Value, TimeSpan.Zero).AddDays(50), response.EffectivePeriodEnd);
        Assert.Equal(10000, response.DebtCents);
        Assert.Equal(other.Revision, (await f.Db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == 2)).Revision);
        Assert.Equal(person.SecurityStamp, (await f.Db.Users.AsNoTracking().SingleAsync(u => u.Id == "admin")).SecurityStamp);
        var retained = await f.Db.Set<GymSubscriptionEntry>().AsNoTracking().SingleAsync(e => e.Id == original.Id);
        Assert.Equal(original.PeriodEndUtc, retained.PeriodEndUtc);
        f.Clock.Now = response.EffectivePeriodEnd!.Value.AddTicks(-1);
        Assert.Equal(10000, (await f.Read()).DebtCents);
        f.Clock.Now = response.EffectivePeriodEnd.Value;
        Assert.Equal(20000, (await f.Read()).DebtCents);
        await f.Apply("Suspend");
        f.Clock.Now = f.Clock.Now.AddDays(3);
        await f.Apply("Resume");
        Assert.Equal(53 * TimeSpan.TicksPerDay, (await f.Db.Set<GymSubscription>().AsNoTracking().SingleAsync()).PausedTicks);
    }

    [Theory]
    [InlineData("Payment", 0)]
    [InlineData("Payment", -1)]
    [InlineData("Price", 0)]
    [InlineData("Price", 1000000000001)]
    [InlineData("Enable", 1)]
    [InlineData("Unknown", 0)]
    public async Task InvalidInputs_AreRejectedBeforePersistence(string action, long amount)
    {
        await using var f = await Fixture.CreateAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => f.Apply(action, amount));
        Assert.Empty(await f.Db.Set<GymSubscriptionEntry>().ToArrayAsync());
    }

    [Fact]
    public async Task Authority_IsValidatedInBusinessAndPersistedRepository_NotClientRoleOrLegacyGym()
    {
        await using var f = await Fixture.CreateAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.ExecuteSubscriptionAsync(1, "platform", false,
            new GymSubscriptionRequest { Action = "Price", Key = Guid.NewGuid(), AmountCents = 10 }));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Service.ExecuteSubscriptionAsync(1, "admin", true,
            new GymSubscriptionRequest { Action = "Price", Key = Guid.NewGuid(), AmountCents = 10 }));
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.GetSubscriptionAsync(0, "platform", true, new GymListRequest()));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { PageSize = 101 }));
        Assert.Empty(await f.Db.Set<GymSubscriptionEntry>().ToArrayAsync());
    }

    [Fact]
    public async Task PaymentDuringSuspension_PreservesPauseAndCannotReactivateOrForgiveRemainingDebt()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        await f.Apply("Suspend");
        f.Clock.Now = f.Clock.Now.AddMonths(4);
        await f.Apply("Payment", 4000);
        var response = await f.Read();
        Assert.Equal("Suspended", response.Status);
        Assert.Equal(6000, response.DebtCents);
        Assert.False((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.Single(await f.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Charge").ToArrayAsync());
    }

    [Fact]
    public async Task InvalidKeyFutureReceiptAndReversedClock_LeavePersistedHistoryUnchanged()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.ExecuteSubscriptionAsync(1, "platform", true,
            new GymSubscriptionRequest { Action = "Suspend" }));
        await Assert.ThrowsAsync<ArgumentException>(() => f.Apply("Payment", 100, received: f.Clock.Now.AddTicks(1)));
        f.Clock.Now = f.Clock.Now.AddTicks(-1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Apply("Suspend"));
        Assert.Equal(3, await f.Db.Set<GymSubscriptionEntry>().CountAsync());
        Assert.True((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
    }

    [Fact]
    public async Task LedgerPagination_DoesNotTruncateDebt_AndNeverPublishesInventedAccrualIds()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        var full = await f.Read();
        var second = await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { Page = 2, PageSize = 1 });
        Assert.Equal(full.Items[1].Id, Assert.Single(second!.Items).Id);
        Assert.Equal(3, second.TotalCount);
        Assert.Equal(10000, second.DebtCents);
        f.Clock.Now = f.Clock.Now.AddMonths(1);
        var empty = await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { Page = 20, PageSize = 1 });
        Assert.Empty(empty!.Items);
        Assert.Equal(3, empty.TotalCount);
        Assert.Equal(20000, empty.DebtCents);
        Assert.Equal(3, await f.Db.Set<GymSubscriptionEntry>().CountAsync());
    }

    [Fact]
    public async Task Ledger_ReturnsNewestPageFirstAndAnnualPaymentsOutsideThePage()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        f.Clock.Now = f.Clock.Now.AddDays(1);
        var payment = await f.Apply("Payment", 1250, received: f.Clock.Now.AddYears(-1));
        f.Clock.Now = f.Clock.Now.AddDays(1);
        var price = await f.Apply("Price", 18000);
        Assert.NotNull(payment);
        Assert.NotNull(price);
        var first = (await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { PageSize = 1 }))!;
        var second = (await f.Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest { Page = 2, PageSize = 1 }))!;
        Assert.Equal(price.Id, Assert.Single(first.Items).Id);
        Assert.Equal(payment.Id, Assert.Single(second.Items).Id);
        Assert.Equal(f.Clock.Now.Year, first.PaymentYear);
        Assert.Equal(1250, first.AnnualPaymentCents);
        Assert.Equal(1, first.AnnualPaymentCount);
        Assert.Equal(first.AnnualPaymentCents, second.AnnualPaymentCents);
        Assert.Equal(first.AnnualPaymentCount, second.AnnualPaymentCount);
        f.Clock.Now = new DateTimeOffset(f.Clock.Now.Year + 1, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var nextYear = await f.Read();
        Assert.Equal(0, nextYear.AnnualPaymentCents);
        Assert.Equal(0, nextYear.AnnualPaymentCount);
    }

    [Fact]
    public async Task RequestKey_IsBoundToActor_AndCancellationCannotCommit()
    {
        await using var f = await Fixture.CreateAsync();
        await f.Start();
        f.Db.Add(new IdentityAccount { Id = "other-platform", Email = "other@example.invalid", NormalizedEmail = "OTHER@EXAMPLE.INVALID", IsPlatformAdministrator = true, EmailConfirmed = true });
        await f.Db.SaveChangesAsync();
        var request = new GymSubscriptionRequest { Action = "Payment", Key = Guid.NewGuid(), AmountCents = 100, ReceivedAt = f.Clock.Now };
        await f.Service.ExecuteSubscriptionAsync(1, "platform", true, request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Service.ExecuteSubscriptionAsync(1, "other-platform", true, request));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Service.ExecuteSubscriptionAsync(1, "platform", true,
            new GymSubscriptionRequest { Action = "Suspend", Key = Guid.NewGuid() }, cancellation.Token));
        Assert.Equal(9900, (await f.Read()).DebtCents);
        Assert.True((await f.Db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == 1)).IsEnabled);
        Assert.Single(await f.Db.Set<GymSubscriptionEntry>().Where(e => e.Kind == "Payment").ToArrayAsync());
    }

    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2024, 1, 31, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private readonly SqliteConnection connection;
        public StaticXDbContext Db { get; }
        public Clock Clock { get; } = new();
        public GymService Service { get; }
        private Fixture(SqliteConnection connection, StaticXDbContext db)
        {
            this.connection = connection;
            Db = db;
            Service = new GymService(new GymRepository(db), TestMapper.Instance, Clock);
        }
        public static async Task<Fixture> CreateAsync(bool admitted = true, string? connectionString = null)
        {
            var connection = new SqliteConnection(connectionString ?? "Data Source=:memory:");
            await connection.OpenAsync();
            var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlite(connection).Options);
            await db.Database.EnsureCreatedAsync();
            db.AddRange(new Gym { Id = 1, Name = "First", IsEnabled = false }, new Gym { Id = 2, Name = "Other" });
            db.AddRange(new IdentityAccount { Id = "platform", Email = "platform@example.invalid", NormalizedEmail = "PLATFORM@EXAMPLE.INVALID", IsPlatformAdministrator = true, EmailConfirmed = true },
                new IdentityAccount { Id = "admin", Email = "admin@example.invalid", NormalizedEmail = "ADMIN@EXAMPLE.INVALID", EmailConfirmed = true, PasswordHash = "opaque", SecurityStamp = "unchanged" });
            db.AddRange(new GymMembership { AccountId = "admin", GymId = 1, Role = AccountRole.GymAdmin, IsAccepted = admitted, IsEnabled = admitted },
                new GymMembership { AccountId = "admin", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            return new Fixture(connection, db);
        }
        public async Task Start()
        {
            await Apply("Price", 10000);
            await Apply("Enable");
        }
        public Task<GymSubscriptionEntryResponse?> Apply(string action, long amount = 0, Guid? key = null, DateTimeOffset? received = null) =>
            Service.ExecuteSubscriptionAsync(1, "platform", true, new GymSubscriptionRequest
            { Action = action, AmountCents = amount, Key = key ?? Guid.NewGuid(), ReceivedAt = action == "Payment" ? received ?? Clock.Now : null });
        public async Task<GymSubscriptionResponse> Read() => (await Service.GetSubscriptionAsync(1, "platform", true, new GymListRequest()))!;
        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
