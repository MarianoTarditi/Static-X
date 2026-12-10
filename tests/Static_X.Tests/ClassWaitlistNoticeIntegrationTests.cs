using BLL;
using BLL.Services.Interfaces;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task Notices_IssuanceIsAtomicUniqueAndDoesNotDispatchInRuntime()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var hold = await db.ClassWaitlistHolds.SingleAsync();
        Assert.Equal(0, await ReconcileAsync(app, hold.ClassId));
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((1, hold.Id, hold.IssuedAt, hold.IssuedAt, 0, ClassWaitlistNoticeState.Pending),
            (notice.GymId, notice.OfferId, notice.CreatedAt, notice.NextAttemptAt, notice.Attempts, notice.State));
        Assert.Null(notice.LeaseId);
        Assert.Null(notice.LeaseExpiresAt);
        Assert.Null(notice.CompletedAt);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
        using (var duplicateScope = Scope(app, out var duplicate))
        {
            duplicate.ClassWaitlistNotices.Add(new ClassWaitlistNotice { GymId = 1, OfferId = hold.Id, CreatedAt = app.Clock.Now, NextAttemptAt = app.Clock.Now });
            await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
        }
        using (var foreignScope = Scope(app, out var foreign))
        {
            foreign.ClassWaitlistNotices.Add(new ClassWaitlistNotice { GymId = 2, OfferId = hold.Id, CreatedAt = app.Clock.Now, NextAttemptAt = app.Clock.Now });
            await Assert.ThrowsAsync<DbUpdateException>(() => foreign.SaveChangesAsync());
        }
        Assert.Equal(1, await db.ClassWaitlistNotices.CountAsync());
    }

    [Fact]
    public async Task Notices_OverlappingProcessorsInvokeFakeOnceWithoutWriteTransaction()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new NoticeFake(async (_, _) =>
        {
            Assert.Null(db.Database.CurrentTransaction);
            entered.SetResult();
            await release.Task;
        });
        var first = new ClassWaitlistNoticeProcessor(new ClassScheduleRepository(db, app.Clock), fake).ProcessAsync(1, 16, default);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        }
        finally { release.TrySetResult(); }
        Assert.Equal(1, await first);
        Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        Assert.Equal(1, fake.Calls);
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((ClassWaitlistNoticeState.Simulated, 1, app.Clock.Now), (notice.State, notice.Attempts, notice.CompletedAt));
        Assert.Null(notice.LeaseId);
        Assert.Null((await finalDb.ClassWaitlistHolds.SingleAsync()).ClosedAt);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Notices_RestartRetriesOnlyWhenDueAndStopsAtThreeAttempts(bool eventuallySucceeds)
    {
        await using var app = await NoticeFixtureAsync();
        var fake = new NoticeFake((_, _) => throw new InvalidOperationException("Test-only failure."));
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            if (eventuallySucceeds && attempt == 3) fake.Action = (_, _) => Task.CompletedTask;
            Assert.Equal(1, await ProcessNoticesAsync(app, fake));
            Assert.Equal(0, await ProcessNoticesAsync(app, fake));
            using var scope = Scope(app, out var db);
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Equal(attempt, notice.Attempts);
            Assert.Null(notice.LeaseId);
            if (attempt < 3)
            {
                Assert.Equal(ClassWaitlistNoticeState.Pending, notice.State);
                Assert.Equal(app.Clock.Now.AddMinutes(1), notice.NextAttemptAt);
                Assert.Null(notice.CompletedAt);
            }
            else
            {
                Assert.Equal(eventuallySucceeds ? ClassWaitlistNoticeState.Simulated : ClassWaitlistNoticeState.Exhausted, notice.State);
                Assert.Equal(app.Clock.Now, notice.CompletedAt);
            }
            app.Clock.Now = app.Clock.Now.AddMinutes(1);
        }
        Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        Assert.Equal(3, fake.Calls);
    }

    [Fact]
    public async Task Notices_AbandonedLeaseRecoversAndFencesStaleOrForeignCompletion()
    {
        await using var app = await NoticeFixtureAsync();
        ClassWaitlistNoticeClaim old;
        using (var scope = Scope(app, out var db))
            old = Assert.IsType<ClassWaitlistNoticeClaim>(await new ClassScheduleRepository(db, app.Clock).ClaimWaitlistNoticeAsync(1, default));
        var fake = new NoticeFake();
        app.Clock.Now = app.Clock.Now.AddMinutes(1).AddTicks(-1);
        Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        app.Clock.Now = app.Clock.Now.AddTicks(1);
        ClassWaitlistNoticeClaim replacement;
        using (var scope = Scope(app, out var db))
        {
            var repository = new ClassScheduleRepository(db, app.Clock);
            replacement = Assert.IsType<ClassWaitlistNoticeClaim>(await repository.ClaimWaitlistNoticeAsync(1, default));
            Assert.NotEqual(old.LeaseId, replacement.LeaseId);
            Assert.False(await repository.CompleteWaitlistNoticeAsync(old, true, default));
            Assert.False(await repository.CompleteWaitlistNoticeAsync(new ClassWaitlistNoticeClaim(2, replacement.OfferId, replacement.LeaseId), true, default));
            Assert.True(await repository.RecheckWaitlistNoticeAsync(replacement, default));
            Assert.True(await repository.CompleteWaitlistNoticeAsync(replacement, true, default));
            Assert.False(await repository.CompleteWaitlistNoticeAsync(replacement, true, default));
        }
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((ClassWaitlistNoticeState.Simulated, 2), (notice.State, notice.Attempts));
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public async Task Notices_RepeatedAbandonedLeasesExhaustWithoutUnboundedRecovery()
    {
        await using var app = await NoticeFixtureAsync();
        for (var i = 0; i < 4; i++)
        {
            using var scope = Scope(app, out var db);
            var claim = Assert.IsType<ClassWaitlistNoticeClaim>(await new ClassScheduleRepository(db, app.Clock).ClaimWaitlistNoticeAsync(1, default));
            Assert.Equal(i == 3, claim.LeaseId == Guid.Empty);
            app.Clock.Now = app.Clock.Now.AddMinutes(1);
        }
        var fake = new NoticeFake();
        Assert.Equal(0, await ProcessNoticesAsync(app, fake));
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((3, ClassWaitlistNoticeState.Exhausted), (notice.Attempts, notice.State));
        Assert.NotNull(notice.CompletedAt);
        Assert.Equal(0, fake.Calls);
    }

    [Theory]
    [InlineData("expiry", false)]
    [InlineData("expiry", true)]
    [InlineData("after expiry", false)]
    [InlineData("offer", false)]
    [InlineData("offer", true)]
    [InlineData("entry", false)]
    [InlineData("entry", true)]
    [InlineData("class", false)]
    [InlineData("class", true)]
    [InlineData("start", false)]
    [InlineData("start", true)]
    [InlineData("gym", false)]
    [InlineData("gym", true)]
    public async Task Notices_StrictClosedStateSuppressesAtClaimAndPreTransportRecheck(string change, bool afterClaim)
    {
        await using var app = await NoticeFixtureAsync();
        ClassWaitlistNoticeClaim? claim = null;
        if (afterClaim)
        {
            using var scope = Scope(app, out var db);
            claim = await new ClassScheduleRepository(db, app.Clock).ClaimWaitlistNoticeAsync(1, default);
        }
        using (var scope = Scope(app, out var db))
        {
            var hold = await db.ClassWaitlistHolds.SingleAsync();
            switch (change)
            {
                case "expiry": app.Clock.Now = hold.ExpiresAt; break;
                case "after expiry": app.Clock.Now = hold.ExpiresAt.AddTicks(1); break;
                case "offer": hold.ClosedAt = app.Clock.Now; hold.ClosureReason = ClassWaitlistHoldClosureReason.Declined; break;
                case "entry": var entry = await db.ClassWaitlistEntries.SingleAsync(); entry.ClosedAt = app.Clock.Now; entry.ClosureReason = ClassWaitlistClosureReason.VoluntaryLeave; break;
                case "class": (await db.GymClassSessions.SingleAsync()).IsCancelled = true; break;
                case "start": app.Clock.Now = StartInstant; break;
                case "gym": (await db.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled = false; break;
            }
            await db.SaveChangesAsync();
        }
        var fake = new NoticeFake();
        if (afterClaim)
        {
            using var scope = Scope(app, out var db);
            Assert.False(await new ClassScheduleRepository(db, app.Clock).RecheckWaitlistNoticeAsync(claim!, default));
            // Expired leases are recovered by the next bounded processing attempt.
        }
        await ProcessNoticesAsync(app, fake);
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, notice.State);
        Assert.NotNull(notice.CompletedAt);
        Assert.Null(notice.LeaseId);
        Assert.Equal(0, fake.Calls);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task Notices_ImmediatelyBeforeDeadlineIsLive_CompletionRechecksClosureOutsideTransport()
    {
        await using var app = await NoticeFixtureAsync();
        using (var scope = Scope(app, out var db)) app.Clock.Now = (await db.ClassWaitlistHolds.SingleAsync()).ExpiresAt.AddTicks(-1);
        var fake = new NoticeFake(async (_, _) =>
        {
            using var scope = Scope(app, out var db);
            Assert.Null(db.Database.CurrentTransaction);
            var hold = await db.ClassWaitlistHolds.SingleAsync();
            hold.ClosedAt = app.Clock.Now;
            hold.ClosureReason = ClassWaitlistHoldClosureReason.Declined;
            await db.SaveChangesAsync();
        });
        Assert.Equal(1, await ProcessNoticesAsync(app, fake));
        Assert.Equal(1, fake.Calls);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, (await finalDb.ClassWaitlistNotices.SingleAsync()).State);
    }

    [Fact]
    public async Task Notices_BatchLimitAndExplicitGymAreEnforced()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var fake = new NoticeFake();
        var processor = new ClassWaitlistNoticeProcessor(new ClassScheduleRepository(db, app.Clock), fake);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(0, 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(1, 0, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(1, 17, default));
        Assert.Equal(0, await processor.ProcessAsync(2, 1, default));
        Assert.Equal(ClassWaitlistNoticeState.Pending, (await db.ClassWaitlistNotices.SingleAsync()).State);
        Assert.Equal(0, fake.Calls);
        var otherClass = Guid.NewGuid();
        db.GymClassSessions.Add(new GymClassSession { Id = otherClass, GymId = 1, TrainerAccountId = "Trainer", Name = "Another",
            StartsAt = StartInstant.AddDays(1), EndsAt = StartInstant.AddDays(1).AddHours(1), Capacity = 1, Revision = Guid.NewGuid() });
        await db.SaveChangesAsync();
        await SeedQueueAsync(app, otherClass, 3);
        Assert.Equal(1, await ReconcileAsync(app, otherClass));
        Assert.Equal(1, await processor.ProcessAsync(1, 1, default));
        Assert.Equal(1, fake.Calls);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(1, await finalDb.ClassWaitlistNotices.CountAsync(n => n.State == ClassWaitlistNoticeState.Pending));
        Assert.Equal(1, await finalDb.ClassWaitlistNotices.CountAsync(n => n.State == ClassWaitlistNoticeState.Simulated));
    }

    private static async Task<PaymentHttpApp> NoticeFixtureAsync(bool grantConsent = true)
    {
        var app = await PaymentHttpApp.CreateAsync();
        using var student = await CreateSecondStudentAsync(app);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var session = await ScheduleAsync(app, admin);
        app.Clock.Now = StartInstant.AddHours(-1);
        await SeedQueueAsync(app, session.Id, 3);
        Assert.Equal(1, await ReconcileAsync(app, session.Id));
        if (grantConsent) await GrantWhatsAppAsync(app, "SecondStudent");
        return app;
    }

    [Fact]
    public async Task Notices_CancellationLeavesDurableLeaseForRestartWithoutRecordingSuccess()
    {
        await using var app = await NoticeFixtureAsync();
        using var cancellation = new CancellationTokenSource();
        var fake = new NoticeFake((_, _) => { cancellation.Cancel(); return Task.FromCanceled(cancellation.Token); });
        using (var scope = Scope(app, out var db))
        {
            var processor = new ClassWaitlistNoticeProcessor(new ClassScheduleRepository(db, app.Clock), fake);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processor.ProcessAsync(1, 1, cancellation.Token));
        }
        using (var scope = Scope(app, out var db))
        {
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Equal((ClassWaitlistNoticeState.Processing, 1), (notice.State, notice.Attempts));
            Assert.NotNull(notice.LeaseId);
            Assert.Equal(app.Clock.Now.AddMinutes(1), notice.LeaseExpiresAt);
            Assert.Null(notice.CompletedAt);
        }
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        Assert.Equal(1, await ProcessNoticesAsync(app, new NoticeFake()));
        using var finalScope = Scope(app, out var finalDb);
        var completed = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((ClassWaitlistNoticeState.Simulated, 2), (completed.State, completed.Attempts));
    }

    [Theory]
    [InlineData(-1, 0, false, false)]
    [InlineData(4, 0, false, false)]
    [InlineData(0, 5, false, false)]
    [InlineData(0, 1, false, false)]
    [InlineData(0, 2, false, false)]
    [InlineData(0, 0, true, false)]
    [InlineData(0, 0, false, true)]
    public async Task Notices_RelationalChecksRejectInvalidProcessingState(int attempts, int state, bool leased, bool past)
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        Guid? leaseId = leased ? Guid.NewGuid() : null;
        var next = past ? app.Clock.Now.AddYears(-1) : app.Clock.Now;
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE ClassWaitlistNotices SET Attempts = {attempts}, State = {state}, LeaseId = {leaseId}, NextAttemptAt = {next}"));
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((ClassWaitlistNoticeState.Pending, 0), (notice.State, notice.Attempts));
        Assert.Null(notice.LeaseId);
        Assert.Null(notice.CompletedAt);
    }

    private static async Task<int> ProcessNoticesAsync(PaymentHttpApp app, NoticeFake fake)
    {
        using var scope = Scope(app, out var db);
        return await new ClassWaitlistNoticeProcessor(new ClassScheduleRepository(db, app.Clock), fake).ProcessAsync(1, 16, default);
    }

    private sealed class NoticeFake : IClassWaitlistNoticeTransport
    {
        public int Calls { get; private set; }
        public Func<int, Guid, Task> Action { get; set; }
        public NoticeFake(Func<int, Guid, Task>? action = null) { Action = action ?? ((_, _) => Task.CompletedTask); }
        public async Task SimulateAsync(int gymId, Guid offerId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal(1, gymId);
            Assert.NotEqual(Guid.Empty, offerId);
            Calls++;
            await Action(gymId, offerId);
        }
    }
}
