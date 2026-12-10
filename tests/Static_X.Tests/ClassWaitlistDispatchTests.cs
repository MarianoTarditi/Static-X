using DAL;
using BLL;
using BLL.Services.Interfaces;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Static_X.API.Integrations;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public void Dispatch_StorageHasIrreversibleAttemptAndDistinctOutcomes()
    {
        Assert.Contains("DispatchStarted", Enum.GetNames<ClassWaitlistNoticeState>());
        Assert.Contains("ProviderAccepted", Enum.GetNames<ClassWaitlistNoticeState>());
        Assert.Contains("ProviderRejected", Enum.GetNames<ClassWaitlistNoticeState>());
        Assert.Contains("DispatchAmbiguous", Enum.GetNames<ClassWaitlistNoticeState>());
        using var db = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var notice = db.Model.FindEntityType(typeof(ClassWaitlistNotice))!;
        Assert.NotNull(notice.FindProperty("DispatchStartedAt"));
        Assert.Equal(512, notice.FindProperty("ProviderMessageId")!.GetMaxLength());
    }

    [Theory]
    [InlineData(200, "accepted", ClassWaitlistNoticeState.ProviderAccepted)]
    [InlineData(400, "rejected", ClassWaitlistNoticeState.ProviderRejected)]
    [InlineData(429, "limited", ClassWaitlistNoticeState.ProviderRejected)]
    [InlineData(408, "timeout", ClassWaitlistNoticeState.DispatchAmbiguous)]
    [InlineData(503, "server", ClassWaitlistNoticeState.DispatchAmbiguous)]
    [InlineData(200, "missing-id", ClassWaitlistNoticeState.DispatchAmbiguous)]
    [InlineData(200, "network", ClassWaitlistNoticeState.DispatchAmbiguous)]
    public async Task Dispatch_SyntheticMetaResponsePersistsObservationOnlyAndNeverReplays(int status, string responseCase,
        ClassWaitlistNoticeState expected)
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var calls = 0;
        bool? transactionOpen = null;
        string? sentRecipient = null;
        string? sentLanguage = null;
        ClassWaitlistNotice? observedBoundary = null;
        using var handler = new DispatchHttpFake(async (request, ct) =>
        {
            calls++;
            transactionOpen = db.Database.CurrentTransaction is not null;
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            sentRecipient = body.RootElement.GetProperty("to").GetString();
            sentLanguage = body.RootElement.GetProperty("template").GetProperty("language").GetProperty("code").GetString();
            using var observerScope = Scope(app, out var observer);
            observedBoundary = await observer.ClassWaitlistNotices.SingleAsync();
            if (responseCase == "network") throw new HttpRequestException("Synthetic sensitive provider detail");
            return new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(responseCase == "missing-id" ? "{}" : "{\"messages\":[{\"id\":\"wamid.synthetic.dispatch\"}]}")
            };
        });
        using var client = new MetaWhatsAppOutboundClient("v23.0", "222", "cupo_disponible", "es_AR", handler);
        var transport = new MetaWhatsAppDispatchTransport(client, () => "synthetic-not-a-credential");
        Assert.Equal(1, await new ClassWaitlistDispatchProcessor(new ClassScheduleRepository(db, app.Clock),
            new DispatchResolver(), transport).ProcessAsync(1, 16, default));
        // Assert outside the transport catch boundary: a broken observation must not masquerade as ambiguity.
        Assert.Equal(false, transactionOpen);
        Assert.Equal(SyntheticSender[1..], sentRecipient);
        Assert.Equal("es_AR", sentLanguage);
        Assert.NotNull(observedBoundary);
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, observedBoundary.State);
        Assert.NotNull(observedBoundary.LeaseId);
        Assert.Equal(app.Clock.Now, observedBoundary.DispatchStartedAt);
        Assert.Null(observedBoundary.LeaseExpiresAt);
        Assert.Null(observedBoundary.CompletedAt);
        using (var checkScope = Scope(app, out var check))
        {
            var notice = await check.ClassWaitlistNotices.SingleAsync();
            Assert.Equal(expected, notice.State);
            Assert.Equal(1, notice.Attempts);
            Assert.Equal(expected == ClassWaitlistNoticeState.ProviderAccepted ? "wamid.synthetic.dispatch" : null, notice.ProviderMessageId);
            Assert.Equal(app.Clock.Now, notice.CompletedAt);
            Assert.Null((await check.ClassWaitlistHolds.SingleAsync()).ClosedAt);
            Assert.Null((await check.ClassWaitlistEntries.SingleAsync()).ClosedAt);
            Assert.Empty(await check.ClassBookings.ToArrayAsync());
        }
        app.Clock.Now = app.Clock.Now.AddMinutes(2);
        Assert.Equal(0, await ProcessDispatchAsync(app, transport));
        var simulation = new NoticeFake();
        Assert.Equal(0, await ProcessNoticesAsync(app, simulation));
        Assert.Equal(0, simulation.Calls);
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("pending")]
    [InlineData("revoked")]
    [InlineData("number")]
    [InlineData("foreign gym")]
    [InlineData("foreign account")]
    [InlineData("foreign ficha")]
    [InlineData("revision")]
    [InlineData("blocked")]
    [InlineData("pending membership")]
    [InlineData("role")]
    [InlineData("suspension")]
    [InlineData("unlinked")]
    [InlineData("inactive")]
    public async Task Dispatch_FreshAuthorizationChangeDuringResolutionSuppressesWithoutAttempt(string change)
    {
        await using var app = await NoticeFixtureAsync(change is not ("absent" or "pending"));
        var resolver = new DispatchResolver(async _ =>
        {
            await ChangeWhatsAppAuthorizationAsync(app, change);
            return SyntheticSender;
        });
        var transport = new DispatchFake();
        Assert.Equal(1, await ProcessDispatchAsync(app, transport, resolver));
        await AssertDispatchSuppressedAsync(app, transport);
    }

    [Theory]
    [InlineData("expiry")]
    [InlineData("after-expiry")]
    [InlineData("closed-offer")]
    [InlineData("closed-entry")]
    [InlineData("cancelled")]
    [InlineData("start")]
    [InlineData("disabled-gym")]
    public async Task Dispatch_FinalBoundarySuppressesClosedOfferOrTenant(string change)
    {
        await using var app = await NoticeFixtureAsync();
        var resolver = new DispatchResolver(async _ =>
        {
            using var scope = Scope(app, out var db);
            var hold = await db.ClassWaitlistHolds.SingleAsync();
            switch (change)
            {
                case "expiry": app.Clock.Now = hold.ExpiresAt; break;
                case "after-expiry": app.Clock.Now = hold.ExpiresAt.AddTicks(1); break;
                case "closed-offer": hold.ClosedAt = app.Clock.Now; hold.ClosureReason = ClassWaitlistHoldClosureReason.Declined; break;
                case "closed-entry": var entry = await db.ClassWaitlistEntries.SingleAsync(); entry.ClosedAt = app.Clock.Now; entry.ClosureReason = ClassWaitlistClosureReason.VoluntaryLeave; break;
                case "cancelled": (await db.GymClassSessions.SingleAsync()).IsCancelled = true; break;
                case "start": app.Clock.Now = StartInstant; break;
                case "disabled-gym": (await db.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled = false; break;
            }
            await db.SaveChangesAsync();
            return SyntheticSender;
        });
        var transport = new DispatchFake();
        Assert.Equal(1, await ProcessDispatchAsync(app, transport, resolver));
        await AssertDispatchSuppressedAsync(app, transport);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("mismatch")]
    [InlineData("noncanonical")]
    [InlineData("changed-verified-digest")]
    public async Task Dispatch_ExactSyntheticNumberBindingIsRequired(string change)
    {
        await using var app = await NoticeFixtureAsync();
        var resolver = new DispatchResolver(async _ =>
        {
            if (change == "changed-verified-digest")
            {
                using var scope = Scope(app, out var db);
                (await db.WaitlistWhatsAppConsents.SingleAsync()).SenderDigest = new string('A', 64);
                await db.SaveChangesAsync();
            }
            return change switch { "missing" => null, "mismatch" => "+9990000000002", "noncanonical" => "9990000000001", _ => SyntheticSender };
        });
        var transport = new DispatchFake();
        Assert.Equal(1, await ProcessDispatchAsync(app, transport, resolver));
        await AssertDispatchSuppressedAsync(app, transport);
    }

    [Fact]
    public async Task Dispatch_OverlappingProcessorsObserveOneCommittedAttemptWithoutHoldingMutex()
    {
        await using var app = await NoticeFixtureAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DispatchFake(async _ =>
        {
            entered.SetResult();
            await release.Task;
            return new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.synthetic");
        });
        var first = ProcessDispatchAsync(app, transport);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, await ProcessDispatchAsync(app, transport));
            using var scope = Scope(app, out var db);
            Assert.Null(await new ClassScheduleRepository(db, app.Clock).ClaimWaitlistNoticeAsync(1, default));
        }
        finally { release.TrySetResult(); }
        Assert.Equal(1, await first);
        Assert.Equal(1, transport.Calls);
    }

    [Fact]
    public async Task Dispatch_CompetingStaleCandidateLosesAtomicClaimAndCannotInvokeAgain()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        await db.ClassWaitlistNotices.SingleAsync(); // Deliberately retain stale tracked pending state.
        var resolved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new DispatchResolver(async _ =>
        {
            resolved.SetResult();
            await release.Task;
            return SyntheticSender;
        });
        var loser = new DispatchFake();
        var first = new ClassWaitlistDispatchProcessor(new ClassScheduleRepository(db, app.Clock), resolver, loser)
            .ProcessAsync(1, 1, default);
        var winner = new DispatchFake();
        try
        {
            await resolved.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, await ProcessDispatchAsync(app, winner));
        }
        finally { release.TrySetResult(); }
        Assert.Equal(1, await first);
        Assert.Equal(1, winner.Calls);
        Assert.Equal(0, loser.Calls);
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.ProviderAccepted, notice.State);
        Assert.Equal(1, notice.Attempts);
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("closed-offer")]
    [InlineData("expired")]
    [InlineData("disabled-gym")]
    public async Task Dispatch_RevocationAfterInvocationCannotEraseObservedAcceptance(string change)
    {
        await using var app = await NoticeFixtureAsync();
        var transport = new DispatchFake(async _ =>
        {
            if (change == "revoked") await ChangeWhatsAppAuthorizationAsync(app, "revoked");
            else
            {
                using var scope = Scope(app, out var db);
                var hold = await db.ClassWaitlistHolds.SingleAsync();
                if (change == "closed-offer") { hold.ClosedAt = app.Clock.Now; hold.ClosureReason = ClassWaitlistHoldClosureReason.Declined; }
                if (change == "expired") app.Clock.Now = hold.ExpiresAt;
                if (change == "disabled-gym") (await db.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled = false;
                await db.SaveChangesAsync();
            }
            return new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.observed");
        });
        Assert.Equal(1, await ProcessDispatchAsync(app, transport));
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.ProviderAccepted, notice.State);
        Assert.Equal("wamid.observed", notice.ProviderMessageId);
        Assert.Equal(1, transport.Calls);
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData("crash")]
    [InlineData("cancel")]
    [InlineData("transport-timeout")]
    public async Task Dispatch_InterruptedOrUncertainAttemptIsNeverReclaimedAfterRestart(string interruption)
    {
        await using var app = await NoticeFixtureAsync();
        using var cancellation = new CancellationTokenSource();
        var transport = new DispatchFake(_ =>
        {
            if (interruption == "cancel") { cancellation.Cancel(); throw new OperationCanceledException(cancellation.Token); }
            throw new OperationCanceledException("Synthetic internal timeout");
        });
        if (interruption == "crash")
        {
            using var scope = Scope(app, out var db);
            var repo = new ClassScheduleRepository(db, app.Clock);
            var binding = Assert.IsType<ClassWaitlistDispatchBinding>(await repo.ReadWaitlistDispatchAsync(1, default));
            Assert.NotNull(await repo.BeginWaitlistDispatchAsync(binding, true, default));
            // Process stops here, before transport/outcome; a real crash might instead be just after transport.
        }
        else if (interruption == "cancel")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessDispatchAsync(app, transport, cancellationToken: cancellation.Token));
        else Assert.Equal(1, await ProcessDispatchAsync(app, transport));
        using (var scope = Scope(app, out var db))
        {
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Equal(interruption == "transport-timeout" ? ClassWaitlistNoticeState.DispatchAmbiguous : ClassWaitlistNoticeState.DispatchStarted, notice.State);
            Assert.NotNull(notice.LeaseId);
            Assert.Null(notice.LeaseExpiresAt);
            Assert.Null(notice.ProviderMessageId);
        }
        app.Clock.Now = app.Clock.Now.AddMinutes(2);
        var replacement = new DispatchFake();
        Assert.Equal(0, await ProcessDispatchAsync(app, replacement));
        var simulation = new NoticeFake();
        Assert.Equal(0, await ProcessNoticesAsync(app, simulation));
        Assert.Equal(0, replacement.Calls);
        Assert.Equal(0, simulation.Calls);
        Assert.Equal(interruption == "crash" ? 0 : 1, transport.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dispatch_OutcomeSaveFailureKeepsDurableMarkerAndCannotResend(bool afterSave)
    {
        await using var app = await NoticeFixtureAsync();
        using (var scope = Scope(app, out var db))
        await using (var failing = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite(db.Database.GetDbConnection()).AddInterceptors(new DispatchSaveFailure(afterSave, false)).Options))
        {
            var transport = new DispatchFake();
            await Assert.ThrowsAsync<InvalidOperationException>(() => new ClassWaitlistDispatchProcessor(
                new ClassScheduleRepository(failing, app.Clock), new DispatchResolver(), transport).ProcessAsync(1, 1, default));
            Assert.Equal(1, transport.Calls);
        }
        using (var scope = Scope(app, out var db))
        {
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
            Assert.Null(notice.CompletedAt);
            Assert.Null(notice.ProviderMessageId);
        }
        app.Clock.Now = app.Clock.Now.AddMinutes(2);
        var replacement = new DispatchFake();
        Assert.Equal(0, await ProcessDispatchAsync(app, replacement));
        Assert.Equal(0, await ProcessNoticesAsync(app, new NoticeFake()));
        Assert.Equal(0, replacement.Calls);
    }

    [Fact]
    public async Task Dispatch_PreAttemptSaveFailureNeverInvokesTransportAndCanBeSafelyRetried()
    {
        await using var app = await NoticeFixtureAsync();
        var transport = new DispatchFake();
        using (var scope = Scope(app, out var db))
        await using (var failing = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite(db.Database.GetDbConnection()).AddInterceptors(new DispatchSaveFailure(false, true)).Options))
            await Assert.ThrowsAsync<InvalidOperationException>(() => new ClassWaitlistDispatchProcessor(
                new ClassScheduleRepository(failing, app.Clock), new DispatchResolver(), transport).ProcessAsync(1, 1, default));
        Assert.Equal(0, transport.Calls);
        using (var scope = Scope(app, out var db))
        {
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Equal(ClassWaitlistNoticeState.Pending, notice.State);
            Assert.Null(notice.DispatchStartedAt);
            Assert.Null(notice.LeaseId);
        }
        Assert.Equal(1, await ProcessDispatchAsync(app, transport));
        Assert.Equal(1, transport.Calls);
    }

    [Fact]
    public async Task Dispatch_CompletionIsFencedToExactAttemptAndCannotOverwriteOutcome()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var repo = new ClassScheduleRepository(db, app.Clock);
        var binding = Assert.IsType<ClassWaitlistDispatchBinding>(await repo.ReadWaitlistDispatchAsync(1, default));
        var attempt = (await repo.BeginWaitlistDispatchAsync(binding, true, default))!.Value;
        Assert.Null(await repo.BeginWaitlistDispatchAsync(binding, true, default));
        var accepted = new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.fenced");
        Assert.False(await repo.CompleteWaitlistDispatchAsync(2, binding.OfferId, attempt, accepted, default));
        Assert.False(await repo.CompleteWaitlistDispatchAsync(1, Guid.NewGuid(), attempt, accepted, default));
        Assert.False(await repo.CompleteWaitlistDispatchAsync(1, binding.OfferId, Guid.NewGuid(), accepted, default));
        Assert.False(await repo.CompleteWaitlistNoticeAsync(new ClassWaitlistNoticeClaim(1, binding.OfferId, attempt), true, default));
        app.Clock.Now = app.Clock.Now.AddMinutes(2);
        Assert.True(await repo.CompleteWaitlistDispatchAsync(1, binding.OfferId, attempt, accepted, default));
        Assert.False(await repo.CompleteWaitlistDispatchAsync(1, binding.OfferId, attempt,
            new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Rejected), default));
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal("wamid.fenced", (await finalDb.ClassWaitlistNotices.SingleAsync()).ProviderMessageId);
    }

    [Fact]
    public async Task Dispatch_BoundsTenantAndUnwiredRuntimeAreEnforced()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var transport = new DispatchFake();
        var processor = new ClassWaitlistDispatchProcessor(new ClassScheduleRepository(db, app.Clock), new DispatchResolver(), transport);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(0, 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(1, 0, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => processor.ProcessAsync(1, 17, default));
        Assert.Equal(0, await processor.ProcessAsync(2, 1, default));
        Assert.Equal(0, transport.Calls);
        Assert.Null(scope.ServiceProvider.GetService<ClassWaitlistDispatchProcessor>());
        Assert.Null(scope.ServiceProvider.GetService<IClassWaitlistDispatchProcessor>());
        Assert.Null(scope.ServiceProvider.GetService<IClassWaitlistDispatchRecipientResolver>());
        Assert.Null(scope.ServiceProvider.GetService<IClassWaitlistDispatchTransport>());
        Assert.Null(scope.ServiceProvider.GetService<MetaWhatsAppOutboundClient>());
        Assert.Equal(ClassWaitlistNoticeState.Pending, (await db.ClassWaitlistNotices.SingleAsync()).State);
    }

    [Theory]
    [InlineData(ClassWaitlistDispatchOutcome.Accepted, "missing")]
    [InlineData(ClassWaitlistDispatchOutcome.Accepted, "oversized")]
    [InlineData(ClassWaitlistDispatchOutcome.Accepted, "control")]
    [InlineData(ClassWaitlistDispatchOutcome.Rejected, "unexpected")]
    [InlineData(ClassWaitlistDispatchOutcome.Ambiguous, "unexpected")]
    public void Dispatch_OnlyAcceptedObservationCanCarryBoundedProviderId(ClassWaitlistDispatchOutcome outcome, string idCase)
    {
        var id = idCase switch { "missing" => null, "oversized" => new string('x', 513), "control" => "unsafe\nidentifier", _ => "wamid.invalid" };
        Assert.Throws<ArgumentException>(() => new ClassWaitlistDispatchResult(outcome, id));
    }

    [Fact]
    public async Task Dispatch_OneTickBeforeDeadlineCanAttemptAndBatchLimitLeavesOtherNoticePending()
    {
        await using var app = await NoticeFixtureAsync();
        using (var scope = Scope(app, out var db))
        {
            var secondClass = Guid.NewGuid();
            db.GymClassSessions.Add(new GymClassSession { Id = secondClass, GymId = 1, TrainerAccountId = "Trainer", Name = "Synthetic second",
                StartsAt = StartInstant.AddDays(1), EndsAt = StartInstant.AddDays(1).AddHours(1), Capacity = 1, Revision = Guid.NewGuid() });
            await db.SaveChangesAsync();
            await SeedQueueAsync(app, secondClass, 3);
            Assert.Equal(1, await ReconcileAsync(app, secondClass));
            var firstHold = await db.ClassWaitlistHolds.SingleAsync(h => h.ClassId != secondClass);
            var secondOffer = await db.ClassWaitlistHolds.Where(h => h.ClassId == secondClass).Select(h => h.Id).SingleAsync();
            (await db.ClassWaitlistNotices.SingleAsync(n => n.OfferId == secondOffer)).NextAttemptAt = firstHold.ExpiresAt.AddTicks(-1);
            await db.SaveChangesAsync();
            app.Clock.Now = firstHold.ExpiresAt.AddTicks(-1);
        }
        var transport = new DispatchFake();
        using (var scope = Scope(app, out var db))
        {
            var processor = new ClassWaitlistDispatchProcessor(new ClassScheduleRepository(db, app.Clock), new DispatchResolver(), transport);
            Assert.Equal(1, await processor.ProcessAsync(1, 1, default));
        }
        Assert.Equal(1, transport.Calls);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal(1, await finalDb.ClassWaitlistNotices.CountAsync(n => n.State == ClassWaitlistNoticeState.ProviderAccepted));
        Assert.Equal(1, await finalDb.ClassWaitlistNotices.CountAsync(n => n.State == ClassWaitlistNoticeState.Pending));
        Assert.Empty(await finalDb.ClassBookings.ToArrayAsync());
    }

    [Theory]
    [InlineData("missing-start")]
    [InlineData("missing-fence")]
    [InlineData("lease-deadline")]
    [InlineData("pending-with-evidence")]
    [InlineData("accepted-without-id")]
    [InlineData("rejected-with-id")]
    [InlineData("ambiguous-with-id")]
    public async Task Dispatch_RelationalConstraintRejectsInvalidAttemptEvidence(string change)
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = Scope(app, out var db);
        var repo = new ClassScheduleRepository(db, app.Clock);
        var binding = Assert.IsType<ClassWaitlistDispatchBinding>(await repo.ReadWaitlistDispatchAsync(1, default));
        Assert.NotNull(await repo.BeginWaitlistDispatchAsync(binding, true, default));
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(async () =>
        {
            switch (change)
            {
                case "missing-start": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET DispatchStartedAt = NULL"); break;
                case "missing-fence": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET LeaseId = NULL"); break;
                case "lease-deadline": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET LeaseExpiresAt = DispatchStartedAt"); break;
                case "pending-with-evidence": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET State = 0, LeaseId = NULL"); break;
                case "accepted-without-id": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET State = 6, CompletedAt = DispatchStartedAt"); break;
                case "rejected-with-id": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET State = 7, CompletedAt = DispatchStartedAt, ProviderMessageId = 'wamid.invalid'"); break;
                case "ambiguous-with-id": await db.Database.ExecuteSqlRawAsync("UPDATE ClassWaitlistNotices SET State = 8, CompletedAt = DispatchStartedAt, ProviderMessageId = 'wamid.invalid'"); break;
            }
        });
        using var finalScope = Scope(app, out var finalDb);
        var notice = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
        Assert.NotNull(notice.LeaseId);
        Assert.Equal(app.Clock.Now, notice.DispatchStartedAt);
        Assert.Null(notice.ProviderMessageId);
    }

    [Fact]
    public async Task Dispatch_SimulationRetryCannotBecomeAProviderAttempt()
    {
        await using var app = await NoticeFixtureAsync();
        Assert.Equal(1, await ProcessNoticesAsync(app, new NoticeFake((_, _) => throw new InvalidOperationException("Synthetic failure"))));
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        var transport = new DispatchFake();
        Assert.Equal(0, await ProcessDispatchAsync(app, transport));
        Assert.Equal(0, transport.Calls);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.Pending, notice.State);
        Assert.Equal(1, notice.Attempts);
        Assert.Null(notice.DispatchStartedAt);
    }

    private static async Task AssertDispatchSuppressedAsync(PaymentHttpApp app, DispatchFake transport)
    {
        Assert.Equal(0, transport.Calls);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.Suppressed, notice.State);
        Assert.Equal(0, notice.Attempts);
        Assert.Null(notice.DispatchStartedAt);
        Assert.Null(notice.LeaseId);
        Assert.Null(notice.ProviderMessageId);
        Assert.NotNull(notice.CompletedAt);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
    }

    private static async Task<int> ProcessDispatchAsync(PaymentHttpApp app, IClassWaitlistDispatchTransport transport,
        DispatchResolver? resolver = null, CancellationToken cancellationToken = default)
    {
        using var scope = Scope(app, out var db);
        return await new ClassWaitlistDispatchProcessor(new ClassScheduleRepository(db, app.Clock), resolver ?? new DispatchResolver(), transport)
            .ProcessAsync(1, 16, cancellationToken);
    }

    private sealed class DispatchResolver : IClassWaitlistDispatchRecipientResolver
    {
        private readonly Func<string, Task<string?>> action;
        public DispatchResolver(Func<string, Task<string?>>? action = null)
        {
            // Explicit test-only binding; no number is derived from a persisted digest or ficha.
            var bindings = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("sender:" + SyntheticSender)))] = SyntheticSender
            };
            this.action = action ?? (digest => Task.FromResult(bindings.GetValueOrDefault(digest)));
        }
        public Task<string?> ResolveAsync(int gymId, Guid offerId, string senderDigest, CancellationToken cancellationToken)
        {
            Assert.Equal(1, gymId);
            Assert.NotEqual(Guid.Empty, offerId);
            return action(senderDigest);
        }
    }

    private sealed class DispatchFake : IClassWaitlistDispatchTransport
    {
        private readonly Func<CancellationToken, Task<ClassWaitlistDispatchResult>> action;
        public int Calls { get; private set; }
        public DispatchFake(Func<CancellationToken, Task<ClassWaitlistDispatchResult>>? action = null)
        {
            this.action = action ?? (_ => Task.FromResult(new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.synthetic")));
        }
        public async Task<(ClassWaitlistDispatchOutcome Outcome, string? MessageId)> DispatchAsync(string recipient, CancellationToken cancellationToken)
        {
            Calls++;
            var result = await action(cancellationToken);
            return (result.Outcome, result.MessageId);
        }
    }

    private sealed class DispatchHttpFake : HttpClientHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action;
        public DispatchHttpFake(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action) { this.action = action; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => action(request, cancellationToken);
    }

    private sealed class DispatchSaveFailure : SaveChangesInterceptor
    {
        private readonly bool afterSave;
        private readonly bool boundary;
        public DispatchSaveFailure(bool afterSave, bool boundary) { this.afterSave = afterSave; this.boundary = boundary; }
        private bool ShouldFail(DbContext? context) => context!.ChangeTracker.Entries<ClassWaitlistNotice>()
            .Any(e => e.Entity.State == (boundary ? ClassWaitlistNoticeState.DispatchStarted : ClassWaitlistNoticeState.ProviderAccepted));
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!afterSave && ShouldFail(eventData.Context)) throw new InvalidOperationException("Synthetic save failure");
            return ValueTask.FromResult(result);
        }
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (afterSave && ShouldFail(eventData.Context)) throw new InvalidOperationException("Synthetic post-save failure");
            return ValueTask.FromResult(result);
        }
    }
}
