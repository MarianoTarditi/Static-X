using DAL.Repositories.Implementation;
using DAL;
using BLL;
using System.Reflection;
using System.Data.Common;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task Reconciliation_EmptyAndForeignOptInDoNotExecuteAnyDatabaseCommand()
    {
        var reject = new RejectReconciliationCommands();
        await using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite("Data Source=:memory:").AddInterceptors(reject).Options);
        var repository = new ClassScheduleRepository(db, TimeProvider.System);
        foreach (var ids in new[] { Array.Empty<int>(), new[] { 2 } })
        {
            var service = new ClassWaitlistReconciler(repository, new ClassWaitlistReconciliationSettings(ids));
            Assert.Null(await service.ReadNextAsync(1, null, default));
            Assert.Equal(0, await service.ReconcileAsync(1, Guid.NewGuid(), default));
        }
        Assert.Equal(0, reject.Commands);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("pending")]
    [InlineData("disabled")]
    [InlineData("suspended")]
    [InlineData("role")]
    [InlineData("inactive")]
    [InlineData("unlinked")]
    [InlineData("foreign membership")]
    [InlineData("coverage")]
    [InlineData("latest payment")]
    [InlineData("booked")]
    public async Task Reconciliation_SkipsIneligibleHeadWithoutConsumingIt(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 2);
        app.Clock.Now = StartInstant.AddHours(-1);
        await SeedQueueAsync(app, session.Id, 3, 4);
        using (var scope = Scope(app, out var db))
        {
            var membership = await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "SecondStudent");
            var student = await db.Alumnos.SingleAsync(s => s.Id == 3);
            switch (change)
            {
                case "blocked": membership.IsBlocked = true; break;
                case "pending": membership.IsAccepted = false; break;
                case "disabled": membership.IsEnabled = false; break;
                case "suspended": membership.StudentAccessSuspended = true; membership.IsEnabled = false; break;
                case "role": membership.Role = AccountRole.Trainer; break;
                case "inactive": student.IsActive = false; break;
                case "unlinked": student.AccountId = null; break;
                case "foreign membership":
                    db.GymMemberships.Remove(membership);
                    db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "SecondStudent", Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
                    break;
                case "coverage": (await db.Payments.SingleAsync(p => p.StudentId == 3)).CoverageEndExclusive = new DateOnly(2026, 12, 1); break;
                case "latest payment":
                    var price = await db.GymPassPrices.SingleAsync();
                    db.Payments.Add(new Payment { GymId = 1, StudentId = 3, Sequence = 2, PriceId = price.Id, AmountCents = price.AmountCents,
                        PaidOn = new DateOnly(2026, 11, 15), Method = PaymentMethod.Cash, ExtensionStart = new DateOnly(2026, 12, 10),
                        CoverageStart = new DateOnly(2026, 12, 10), CoverageEndExclusive = new DateOnly(2027, 1, 9), ActorId = "GymAdmin",
                        CreatedAt = app.Clock.Now, IdempotencyKey = "later", RequestFingerprint = "fixture" });
                    break;
                case "booked": db.ClassBookings.Add(new ClassBooking { Id = Guid.NewGuid(), GymId = 1, ClassId = session.Id, StudentId = 3, ReservedAt = app.Clock.Now }); break;
            }
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, await ReconcileAsync(app, session.Id));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(4, (await finalDb.ClassWaitlistHolds.SingleAsync()).StudentId);
        Assert.All(await finalDb.ClassWaitlistEntries.ToArrayAsync(), entry => Assert.Null(entry.ClosedAt));
        Assert.Equal(change == "booked" ? 1 : 0, await finalDb.ClassBookings.CountAsync());
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    public async Task Reconciliation_StrictExpiryClosesBothRecordsAndAdvancesAfterRestart(int ticks, int changes)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var original = await SeedOfferAsync(app, session.Id, 3);
        await SeedQueueAsync(app, session.Id, 4);
        app.Clock.Now = original.ExpiresAt.AddTicks(ticks);
        Assert.Equal(changes, await ReconcileAsync(app, session.Id));
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
        using var scope = Scope(app, out var db);
        var old = await db.ClassWaitlistHolds.SingleAsync(h => h.Id == original.Id);
        var entry = await db.ClassWaitlistEntries.SingleAsync(e => e.Id == original.EntryId);
        if (ticks < 0) { Assert.Null(old.ClosedAt); Assert.Null(entry.ClosedAt); }
        else
        {
            Assert.Equal((app.Clock.Now, ClassWaitlistHoldClosureReason.Expired), (old.ClosedAt, old.ClosureReason));
            Assert.Equal((app.Clock.Now, ClassWaitlistClosureReason.OfferExpired), (entry.ClosedAt, entry.ClosureReason));
            Assert.Equal(4, (await db.ClassWaitlistHolds.SingleAsync(h => h.ClosedAt == null)).StudentId);
        }
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconciliation_DiscoversAndClosesDueOffersAfterStartOrCancellation(bool cancelled)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        if (cancelled)
        {
            using var scope = Scope(app, out var db);
            await db.GymClassSessions.ExecuteUpdateAsync(u => u.SetProperty(s => s.IsCancelled, true));
        }
        else app.Clock.Now = StartInstant.AddHours(1);
        using (var scope = Scope(app, out var db))
            Assert.Equal(session.Id, await new ClassScheduleRepository(db, app.Clock).ReadNextReconciliationClassAsync(1, null, default));
        Assert.Equal(1, await ReconcileAsync(app, session.Id));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(cancelled ? ClassWaitlistHoldClosureReason.ClassCancelled : ClassWaitlistHoldClosureReason.Expired,
            (await finalDb.ClassWaitlistHolds.SingleAsync()).ClosureReason);
        Assert.NotNull((await finalDb.ClassWaitlistEntries.SingleAsync()).ClosedAt);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData("gym")]
    [InlineData("start")]
    [InlineData("cancel")]
    [InlineData("capacity")]
    [InlineData("coverage")]
    [InlineData("fifo")]
    [InlineData("offer")]
    public async Task Reconciliation_RechecksFreshFactsAfterCompetingWriter(string change)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = StartInstant.AddHours(-1);
        await SeedQueueAsync(app, session.Id, 3, 4);
        var gate = new TransactionGate { Armed = true };
        using var factory = WithAdminInterceptor(app, gate);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var pending = new ClassScheduleRepository(db, app.Clock).ReconcileWaitlistAsync(1, session.Id,
            instant => DateOnly.FromDateTime(instant.UtcDateTime.AddHours(-3)), default);
        try
        {
            await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            using var competingScope = Scope(app, out var competing);
            switch (change)
            {
                case "gym": await competing.Gimnasios.Where(g => g.Id == 1).ExecuteUpdateAsync(u => u.SetProperty(g => g.IsEnabled, false)); break;
                case "start": app.Clock.Now = StartInstant; break;
                case "cancel": await competing.GymClassSessions.ExecuteUpdateAsync(u => u.SetProperty(s => s.IsCancelled, true)); break;
                case "capacity": competing.ClassBookings.Add(new ClassBooking { Id = Guid.NewGuid(), GymId = 1, ClassId = session.Id, StudentId = 4, ReservedAt = app.Clock.Now }); break;
                case "coverage": await competing.Payments.Where(p => p.StudentId == 3).ExecuteUpdateAsync(u => u.SetProperty(p => p.CoverageEndExclusive, new DateOnly(2026, 12, 1))); break;
                case "fifo": await competing.ClassWaitlistEntries.Where(e => e.StudentId == 3).ExecuteUpdateAsync(u => u.SetProperty(e => e.ClosedAt, app.Clock.Now).SetProperty(e => e.ClosureReason, ClassWaitlistClosureReason.VoluntaryLeave)); break;
                case "offer": Assert.Equal(1, await ReconcileAsync(app, session.Id)); break;
            }
            await competing.SaveChangesAsync();
        }
        finally { gate.Release.TrySetResult(); }
        Assert.Equal(change is "coverage" or "fifo" ? 1 : 0, await pending);
        using var finalScope = Scope(app, out var finalDb);
        var holds = await finalDb.ClassWaitlistHolds.ToArrayAsync();
        Assert.Equal(change is "coverage" or "fifo" or "offer" ? 1 : 0, holds.Length);
        if (change is "coverage" or "fifo") Assert.Equal(4, holds[0].StudentId);
        Assert.Equal(change == "capacity" ? 1 : 0, await finalDb.ClassBookings.CountAsync());
    }

    [Fact]
    public async Task Reconciliation_ClockIsRecomputedAfterActualTenantLock()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        await SeedQueueAsync(app, session.Id, 3);
        using var factory = WithAdminInterceptor(app, new AdvanceAtReconciliationLock(() => app.Clock.Now = StartInstant));
        using var scope = factory.Services.CreateScope();
        var repository = new ClassScheduleRepository(scope.ServiceProvider.GetRequiredService<StaticXDbContext>(), app.Clock);
        Assert.Equal(0, await repository.ReconcileWaitlistAsync(1, session.Id, _ => new DateOnly(2026, 12, 4), default));
        using var finalScope = Scope(app, out var db);
        Assert.Empty(await db.ClassWaitlistHolds.ToArrayAsync());
    }

    [Fact]
    public async Task Reconciliation_FailureAfterReplacementSaveRollsBackExpiryAndIssuance_RestartRetriesExactlyOnce()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        var hold = await SeedOfferAsync(app, session.Id, 3);
        await SeedQueueAsync(app, session.Id, 4);
        app.Clock.Now = hold.ExpiresAt;
        using (var factory = WithAdminInterceptor(app, new FailReconciliationReplacement()))
        using (var scope = factory.Services.CreateScope())
        {
            var repository = new ClassScheduleRepository(scope.ServiceProvider.GetRequiredService<StaticXDbContext>(), app.Clock);
            await Assert.ThrowsAsync<DbUpdateException>(() => repository.ReconcileWaitlistAsync(1, session.Id, _ => new DateOnly(2026, 12, 4), default));
        }
        using (var scope = Scope(app, out var db))
        {
            Assert.Null((await db.ClassWaitlistHolds.SingleAsync()).ClosedAt);
            Assert.Empty(await db.ClassWaitlistNotices.ToArrayAsync());
            Assert.All(await db.ClassWaitlistEntries.ToArrayAsync(), e => Assert.Null(e.ClosedAt));
            Assert.Empty(await db.ClassBookings.ToArrayAsync());
        }
        Assert.Equal(2, await ReconcileAsync(app, session.Id));
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((await finalDb.ClassWaitlistHolds.SingleAsync(h => h.StudentId == 4)).Id, notice.OfferId);
        Assert.Equal(ClassWaitlistNoticeState.Pending, notice.State);
    }

    [Fact]
    public async Task Reconciliation_KeysetAdvancesPastNoOpClass_AndScopesToEnabledGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        await SeedQueueAsync(app, session.Id, 3);
        using var scope = Scope(app, out var db);
        var otherId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        db.GymClassSessions.Add(new GymClassSession { Id = otherId, GymId = 1, Name = "Other", TrainerAccountId = "Trainer",
            StartsAt = StartInstant.AddDays(1), EndsAt = StartInstant.AddDays(1).AddHours(1), Capacity = 1, Revision = Guid.NewGuid() });
        db.ClassWaitlistEntries.Add(new ClassWaitlistEntry { Id = Guid.NewGuid(), GymId = 1, ClassId = otherId, StudentId = 4, Sequence = 1, EnqueuedAt = app.Clock.Now });
        await db.GymMemberships.Where(m => m.AccountId == "SecondStudent").ExecuteUpdateAsync(u => u.SetProperty(m => m.IsBlocked, true));
        await db.SaveChangesAsync();
        var repository = new ClassScheduleRepository(db, app.Clock);
        Assert.Equal(session.Id, await repository.ReadNextReconciliationClassAsync(1, null, default));
        Assert.Equal(0, await repository.ReconcileWaitlistAsync(1, session.Id, _ => new DateOnly(2026, 12, 4), default));
        Assert.Equal(otherId, await repository.ReadNextReconciliationClassAsync(1, session.Id, default));
        Assert.Equal(1, await repository.ReconcileWaitlistAsync(1, otherId, _ => new DateOnly(2026, 12, 4), default));
        Assert.Null(await repository.ReadNextReconciliationClassAsync(1, otherId, default));
        Assert.Null(await repository.ReadNextReconciliationClassAsync(2, null, default));
        Assert.Equal(0, await repository.ReconcileWaitlistAsync(2, session.Id, _ => new DateOnly(2026, 12, 4), default));
        await db.Gimnasios.Where(g => g.Id == 1).ExecuteUpdateAsync(u => u.SetProperty(g => g.IsEnabled, false));
        Assert.Null(await repository.ReadNextReconciliationClassAsync(1, null, default));
        Assert.Equal(0, await repository.ReconcileWaitlistAsync(1, session.Id, _ => new DateOnly(2026, 12, 4), default));
        Assert.Equal(4, (await db.ClassWaitlistHolds.SingleAsync()).StudentId);
    }

    [Fact]
    public async Task Reconciliation_IssuanceAndDueClosuresAreBoundedAcrossFreshContexts()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 40);
        using (var scope = Scope(app, out var db))
        {
            var price = await db.GymPassPrices.SingleAsync();
            for (var i = 10; i < 45; i++)
            {
                var accountId = $"Waiter{i}";
                db.Users.Add(new IdentityAccount { Id = accountId, UserName = accountId, NormalizedUserName = accountId.ToUpperInvariant(),
                    Email = $"{accountId}@example.invalid", NormalizedEmail = $"{accountId}@example.invalid".ToUpperInvariant(), EmailConfirmed = true });
                db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = accountId, Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
                db.Alumnos.Add(new Student { Id = i, GymId = 1, AccountId = accountId, FirstName = "Waiter", LastName = i.ToString(), Email = $"{accountId}@example.invalid" });
                db.Payments.Add(new Payment { GymId = 1, StudentId = i, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents,
                    PaidOn = new DateOnly(2026, 11, 15), Method = PaymentMethod.Cash, ExtensionStart = new DateOnly(2026, 11, 15),
                    CoverageStart = new DateOnly(2026, 11, 15), CoverageEndExclusive = new DateOnly(2026, 12, 15),
                    ActorId = "GymAdmin", CreatedAt = app.Clock.Now, IdempotencyKey = accountId, RequestFingerprint = "fixture" });
            }
            await db.SaveChangesAsync();
        }
        await SeedQueueAsync(app, session.Id, Enumerable.Range(10, 35).ToArray());
        Assert.Equal(16, await ReconcileAsync(app, session.Id));
        using (var scope = Scope(app, out var db))
            Assert.Equal(Enumerable.Range(10, 16), await db.ClassWaitlistHolds.OrderBy(h => h.StudentId).Select(h => h.StudentId).ToArrayAsync());
        Assert.Equal(16, await ReconcileAsync(app, session.Id));
        Assert.Equal(3, await ReconcileAsync(app, session.Id));
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
        app.Clock.Now = StartInstant;
        Assert.Equal(32, await ReconcileAsync(app, session.Id));
        Assert.Equal(3, await ReconcileAsync(app, session.Id));
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(35, await finalDb.ClassWaitlistHolds.CountAsync());
        Assert.All(await finalDb.ClassWaitlistHolds.ToArrayAsync(), h => Assert.Equal(ClassWaitlistHoldClosureReason.Expired, h.ClosureReason));
        Assert.All(await finalDb.ClassWaitlistEntries.ToArrayAsync(), e => Assert.Equal(ClassWaitlistClosureReason.OfferExpired, e.ClosureReason));
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task Reconciliation_ConfirmedSeatsAndLiveOffersConserveCapacityAndUnofferedFifo()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var booked = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var next = await CreateSecondStudentAsync(app, "FourthStudent", 5);
        using var tail = await CreateSecondStudentAsync(app, "FifthStudent", 6);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin, capacity: 3);
        var existing = await SeedOfferAsync(app, session.Id, 3);
        await SeedQueueAsync(app, session.Id, 4, 5, 6);
        using (var scope = Scope(app, out var db))
        {
            db.ClassBookings.Add(new ClassBooking { Id = Guid.NewGuid(), GymId = 1, ClassId = session.Id, StudentId = 4, ReservedAt = app.Clock.Now });
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, await ReconcileAsync(app, session.Id));
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(new[] { 3, 5 }, await finalDb.ClassWaitlistHolds.OrderBy(h => h.StudentId).Select(h => h.StudentId).ToArrayAsync());
        Assert.Equal(existing.Id, (await finalDb.ClassWaitlistHolds.SingleAsync(h => h.StudentId == 3)).Id);
        Assert.Equal(1, await finalDb.ClassBookings.CountAsync());
        Assert.All(await finalDb.ClassWaitlistEntries.ToArrayAsync(), e => Assert.Null(e.ClosedAt));
    }

    [Fact]
    public void Reconciliation_SqlServerQueriesTranslateOfflineWithServerSideBounds()
    {
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var repository = new ClassScheduleRepository(db, TimeProvider.System);
        IQueryable<T> Query<T>(string name, params object[] arguments) => (IQueryable<T>)typeof(ClassScheduleRepository)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(repository, arguments)!;
        var id = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
        var candidates = Query<GymClassSession>("ReconciliationClasses", 1, id, now).OrderBy(s => s.Id).Take(1).ToQueryString();
        var due = Query<ClassWaitlistHold>("DueOffers", 1, id, false, now).ToQueryString();
        var eligible = Query<ClassWaitlistEntry>("EligibleWaiters", 1, new GymClassSession { Id = id, GymId = 1, StartsAt = now.AddDays(1) }, new DateOnly(2026, 12, 4)).Take(16).ToQueryString();
        foreach (var sql in new[] { candidates, due, eligible })
        {
            Assert.Contains("TOP(", sql);
            Assert.Contains("ORDER BY", sql);
            Assert.DoesNotContain("OFFSET", sql);
        }
        Assert.Contains("[IsEnabled]", candidates);
        Assert.Contains("[ExpiresAt] >", due);
        Assert.Contains("[CoverageEndExclusive]", eligible);
        Assert.Contains("[Sequence]", eligible);
    }

    private sealed class RejectReconciliationCommands : DbCommandInterceptor
    {
        public int Commands;
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        { Commands++; throw new InvalidOperationException("Unexpected persistence call."); }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        { Commands++; throw new InvalidOperationException("Unexpected persistence call."); }
    }

    private sealed class AdvanceAtReconciliationLock : DbCommandInterceptor
    {
        private readonly Action advance;
        public AdvanceAtReconciliationLock(Action advance) { this.advance = advance; }
        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("UPDATE \"Gimnasios\"", StringComparison.Ordinal)) advance();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailReconciliationReplacement : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<ClassWaitlistHold>().Any(e => e.Entity.StudentId == 4))
                throw new DbUpdateException("Fixture failure after replacement save.");
            return ValueTask.FromResult(result);
        }
    }

    [Theory]
    [InlineData(60, 30)]
    [InlineData(5, 5)]
    public async Task Reconciliation_ExistingVacancyOffersFirstEligibleWithoutBooking_AndClampsExpiry(int minutes, int duration)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var first = await CreateSecondStudentAsync(app);
        using var next = await CreateSecondStudentAsync(app, "ThirdStudent", 4);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = StartInstant.AddMinutes(-minutes);
        await SeedQueueAsync(app, session.Id, 3, 4);
        Assert.Equal(1, await ReconcileAsync(app, session.Id));
        using var scope = Scope(app, out var db);
        var hold = await db.ClassWaitlistHolds.SingleAsync();
        Assert.Equal(3, hold.StudentId);
        Assert.Equal(app.Clock.Now, hold.IssuedAt);
        Assert.Equal(app.Clock.Now.AddMinutes(duration), hold.ExpiresAt);
        Assert.Null(hold.ClosedAt);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
        Assert.Equal(0, await ReconcileAsync(app, session.Id));
    }

    private static async Task SeedQueueAsync(PaymentHttpApp app, Guid classId, params int[] students)
    {
        using var scope = Scope(app, out var db);
        var last = await db.ClassWaitlistEntries.Where(e => e.ClassId == classId).MaxAsync(e => (long?)e.Sequence) ?? 0;
        foreach (var student in students)
            db.ClassWaitlistEntries.Add(new ClassWaitlistEntry { Id = Guid.NewGuid(), GymId = 1, ClassId = classId,
                StudentId = student, Sequence = ++last, EnqueuedAt = app.Clock.Now });
        await db.SaveChangesAsync();
    }

    private static async Task<int> ReconcileAsync(PaymentHttpApp app, Guid classId)
    {
        using var scope = Scope(app, out var db);
        return await new ClassWaitlistReconciler(new ClassScheduleRepository(db, app.Clock),
            new ClassWaitlistReconciliationSettings([1])).ReconcileAsync(1, classId, default);
    }
}
