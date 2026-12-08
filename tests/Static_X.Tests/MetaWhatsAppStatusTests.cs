using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DAL;
using BLL;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Theory]
    [InlineData("read,delivered,sent,read,failed,sent")]
    [InlineData("failed,sent,delivered,read,failed")]
    public async Task Status_DuplicatesAndOutOfOrderAccumulateWithoutRegressingOrResending(string sequence)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        var expectedEvidence = 0;
        foreach (var status in sequence.Split(','))
        {
            using var response = await StatusPost(client, StatusPayload(attempt, status));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            expectedEvidence |= status switch { "sent" => 1, "delivered" => 3, "read" => 7, _ => 8 };
            using var eventScope = Scope(app, out var eventDb);
            Assert.Equal(expectedEvidence, (int)(await eventDb.ClassWaitlistNotices.SingleAsync()).DeliveryEvidence);
        }
        app.Clock.Now = app.Clock.Now.AddHours(1);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal((ClassWaitlistDispatchEvidence)15, notice.DeliveryEvidence);
        Assert.Equal("wamid.status", notice.StatusMessageId);
        Assert.False(notice.StatusConflict);
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
        Assert.Null(notice.ProviderMessageId);
        Assert.Null(notice.CompletedAt);
        Assert.Null((await db.ClassWaitlistHolds.SingleAsync()).ClosedAt);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
        var transport = new DispatchFake();
        Assert.Equal(0, await ProcessDispatchAsync(app, transport));
        Assert.Equal(0, await ProcessNoticesAsync(app, new NoticeFake()));
        Assert.Equal(0, transport.Calls);
    }

    [Theory]
    [InlineData("accepted", false)]
    [InlineData("accepted", true)]
    [InlineData("ambiguous", false)]
    [InlineData("ambiguous", true)]
    [InlineData("conflicting", false)]
    [InlineData("conflicting", true)]
    [InlineData("rejected", false)]
    [InlineData("rejected", true)]
    public async Task Status_CallbackAndHttpCompletionRaceKeepIndependentEvidence(string outcome, bool callbackFirst)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        async Task Callback()
        {
            using var response = await StatusPost(client, StatusPayload(attempt, "delivered"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        async Task Complete()
        {
            using var scope = Scope(app, out var db);
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            var result = outcome switch
            {
                "accepted" => new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.status"),
                "conflicting" => new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Accepted, "wamid.other"),
                "rejected" => new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Rejected),
                _ => new ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome.Ambiguous)
            };
            Assert.True(await new ClassScheduleRepository(db, app.Clock).CompleteWaitlistDispatchAsync(1, notice.OfferId, attempt, result, default));
        }
        if (callbackFirst) { await Callback(); await Complete(); }
        else { await Complete(); await Callback(); }
        using var finalScope = Scope(app, out var finalDb);
        var final = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(outcome switch { "accepted" or "conflicting" => ClassWaitlistNoticeState.ProviderAccepted,
            "rejected" => ClassWaitlistNoticeState.ProviderRejected, _ => ClassWaitlistNoticeState.DispatchAmbiguous }, final.State);
        Assert.Equal(outcome is "accepted" ? "wamid.status" : outcome is "conflicting" ? "wamid.other" : null, final.ProviderMessageId);
        Assert.Equal(outcome == "conflicting" && !callbackFirst ? null : "wamid.status", final.StatusMessageId);
        Assert.Equal(outcome == "conflicting" && !callbackFirst ? ClassWaitlistDispatchEvidence.None :
            ClassWaitlistDispatchEvidence.Sent | ClassWaitlistDispatchEvidence.Delivered, final.DeliveryEvidence);
        Assert.Equal(outcome is "conflicting" or "rejected", final.StatusConflict);
        Assert.Equal(app.Clock.Now, final.CompletedAt);
        Assert.Equal(0, await ProcessDispatchAsync(app, new DispatchFake()));
    }

    [Fact]
    public async Task Status_OpaqueReferenceAndExactIdentityAreDurableBeforeSyntheticInvocation()
    {
        await using var app = await NoticeFixtureAsync();
        Guid reference = default;
        ClassWaitlistNotice? boundary = null;
        HttpStatusCode? callbackResponse = null;
        using var handler = new DispatchHttpFake(async (request, ct) =>
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            reference = Guid.ParseExact(json.RootElement.GetProperty("biz_opaque_callback_data").GetString()!, "N");
            using (var scope = Scope(app, out var db)) boundary = await db.ClassWaitlistNotices.SingleAsync();
            await using var factory = StatusFactory(app);
            using var client = StatusClient(factory);
            using var response = await StatusPost(client, StatusPayload(reference, "read"));
            callbackResponse = response.StatusCode;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"messages\":[{\"id\":\"wamid.status\"}]}") };
        });
        using var outbound = new MetaWhatsAppOutboundClient("v23.0", "222", "cupo_disponible", "es_AR", handler);
        var transport = new MetaWhatsAppCorrelatedDispatchTransport("111", outbound, () => "synthetic-not-a-credential");
        Assert.Equal(1, await ProcessDispatchAsync(app, transport));
        Assert.NotEqual(Guid.Empty, reference);
        Assert.NotNull(boundary);
        Assert.Equal(reference, boundary.LeaseId);
        Assert.Equal("111", boundary.DispatchWabaId);
        Assert.Equal("222", boundary.DispatchPhoneNumberId);
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, boundary.State);
        Assert.Equal(HttpStatusCode.OK, callbackResponse);
        using var finalScope = Scope(app, out var finalDb);
        var final = await finalDb.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.ProviderAccepted, final.State);
        Assert.Equal((ClassWaitlistDispatchEvidence)7, final.DeliveryEvidence);
        Assert.Equal("wamid.status", final.ProviderMessageId);
        Assert.Equal("wamid.status", final.StatusMessageId);
        Assert.False(final.StatusConflict);
        Assert.Equal(0, await ProcessDispatchAsync(app, transport));
    }

    [Theory]
    [InlineData("unknown-attempt")]
    [InlineData("old-unfenced")]
    [InlineData("foreign-gym")]
    [InlineData("unconfigured-waba")]
    [InlineData("unconfigured-phone")]
    [InlineData("changed-frozen-identity")]
    [InlineData("missing-reference")]
    [InlineData("empty-reference")]
    [InlineData("malformed-reference")]
    [InlineData("unsupported-status")]
    [InlineData("empty-id")]
    [InlineData("oversized-id")]
    [InlineData("unsigned")]
    [InlineData("no-handler")]
    public async Task Status_NoValidExactProofLeavesAttemptUnresolvedAndNeverReclaims(string kind)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app, kind != "old-unfenced");
        await using var enabled = StatusFactory(app, kind != "no-handler");
        await using var factory = enabled.WithWebHostBuilder(builder =>
        {
            if (kind == "foreign-gym") builder.UseSetting("MetaWhatsApp:Recipients:0:GymId", "2");
            if (kind == "changed-frozen-identity") builder.UseSetting("MetaWhatsApp:Recipients:0:PhoneNumberId", "333");
        });
        using var client = StatusClient(factory);
        var body = StatusPayload(kind == "unknown-attempt" ? Guid.NewGuid() : attempt,
            kind == "unsupported-status" ? "unknown" : "delivered", kind switch {
                "empty-id" => "", "oversized-id" => new string('x', 513), _ => "wamid.status" },
            kind == "unconfigured-waba" ? "333" : "111", kind is "unconfigured-phone" or "changed-frozen-identity" ? "333" : "222");
        if (kind == "missing-reference") body = body.Replace("biz_opaque_callback_data", "irrelevant");
        if (kind == "empty-reference") body = body.Replace(attempt.ToString("N"), Guid.Empty.ToString("N"));
        if (kind == "malformed-reference") body = body.Replace(attempt.ToString("N"), "not-an-attempt");
        using var response = await StatusPost(client, body, kind != "unsigned");
        Assert.Equal(kind == "unsigned" ? HttpStatusCode.Unauthorized : HttpStatusCode.OK, response.StatusCode);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
        Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
        Assert.Null(notice.StatusMessageId);
        Assert.False(notice.StatusConflict);
        Assert.Null(notice.CompletedAt);
        Assert.Null(notice.ProviderMessageId);
        Assert.Equal(0, await ProcessDispatchAsync(app, new DispatchFake()));
    }

    [Fact]
    public async Task Status_ConflictingCallbackIdentifierCannotOverwriteFirstEvidenceOrClearConflict()
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        foreach (var (id, status) in new[] { ("wamid.status", "sent"), ("wamid.other", "read"), ("wamid.status", "delivered") })
        {
            using var response = await StatusPost(client, StatusPayload(attempt, status, id));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal("wamid.status", notice.StatusMessageId);
        Assert.Equal((ClassWaitlistDispatchEvidence)3, notice.DeliveryEvidence);
        Assert.True(notice.StatusConflict);
        Assert.Null(notice.ProviderMessageId);
        Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
    }

    [Theory]
    [InlineData("invalid-json")]
    [InlineData("duplicate-property")]
    [InlineData("malformed-later")]
    [InlineData("budget")]
    [InlineData("oversized")]
    public async Task Status_InvalidEnvelopeNeverPartiallyRecordsEarlierEvidence(string kind)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        var body = StatusPayload(attempt, "read");
        body = kind switch
        {
            "invalid-json" => body[..^1],
            "duplicate-property" => body.Replace("\"status\":\"read\"", "\"status\":\"read\",\"status\":\"failed\""),
            "malformed-later" => body[..^2] + ",42]}",
            "budget" => body.Replace("\"statuses\":[", "\"statuses\":[" + string.Concat(Enumerable.Repeat("{},", 257))),
            _ => body + new string(' ', 65537)
        };
        using var response = await StatusPost(client, body);
        Assert.Equal(kind == "oversized" ? HttpStatusCode.RequestEntityTooLarge : HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
        Assert.Null(notice.StatusMessageId);
        Assert.False(notice.StatusConflict);
    }

    [Theory]
    [InlineData("missing-identity")]
    [InlineData("partial-identity")]
    [InlineData("missing-attempt")]
    [InlineData("unpaired-evidence")]
    [InlineData("invalid-flags")]
    public async Task Status_RelationalChecksRejectUnfencedOrUnpairedEvidence(string kind)
    {
        await using var app = await NoticeFixtureAsync();
        await BeginStatusAttempt(app);
        using var scope = Scope(app, out var db);
        var sql = kind switch
        {
            "missing-identity" => "UPDATE ClassWaitlistNotices SET DispatchWabaId = NULL, DispatchPhoneNumberId = NULL, DeliveryEvidence = 1, StatusMessageId = 'wamid.invalid'",
            "partial-identity" => "UPDATE ClassWaitlistNotices SET DispatchPhoneNumberId = NULL",
            "missing-attempt" => "UPDATE ClassWaitlistNotices SET LeaseId = NULL",
            "unpaired-evidence" => "UPDATE ClassWaitlistNotices SET DeliveryEvidence = 1",
            _ => "UPDATE ClassWaitlistNotices SET DeliveryEvidence = 16, StatusMessageId = 'wamid.invalid'"
        };
        await Assert.ThrowsAsync<Microsoft.Data.Sqlite.SqliteException>(() => db.Database.ExecuteSqlRawAsync(sql));
        db.ChangeTracker.Clear();
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal("111", notice.DispatchWabaId);
        Assert.Equal("222", notice.DispatchPhoneNumberId);
        Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
        Assert.Null(notice.StatusMessageId);
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("attempt")]
    [InlineData("waba")]
    [InlineData("phone")]
    [InlineData("id")]
    [InlineData("status")]
    public async Task Status_BusinessValidationRejectsInvalidProofIndependentlyOfHttp(string kind)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        using var scope = Scope(app, out var db);
        var service = new ClassWaitlistDispatchStatusService(new ClassScheduleRepository(db, app.Clock));
        Assert.False(await service.RecordAsync(kind == "tenant" ? 0 : 1, new ClassWaitlistDispatchStatusRequest(
            kind == "attempt" ? Guid.Empty : attempt, kind == "waba" ? "bad" : "111", kind == "phone" ? "bad" : "222",
            kind == "id" ? "unsafe\nidentifier" : "wamid.status", kind == "status" ? "unknown" : "read"), default));
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Null(notice.StatusMessageId);
        Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
    }

    [Fact]
    public async Task Status_RuntimeHasNoStatusOrCorrelatedTransportRegistration()
    {
        await using var app = await NoticeFixtureAsync();
        using var scope = app.Factory.Services.CreateScope();
        Assert.Null(scope.ServiceProvider.GetService<IClassWaitlistDispatchStatusService>());
        Assert.Null(scope.ServiceProvider.GetService<ClassWaitlistDispatchStatusService>());
        Assert.Null(scope.ServiceProvider.GetService<IClassWaitlistDispatchCorrelatedTransport>());
        Assert.Null(scope.ServiceProvider.GetService<MetaWhatsAppCorrelatedDispatchTransport>());
    }

    [Fact]
    public async Task Status_RecordedEvidenceSurvivesLaterRevocationExpiryAndTenantDisablement()
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        await ChangeWhatsAppAuthorizationAsync(app, "revoked");
        using (var scope = Scope(app, out var db))
        {
            (await db.Gimnasios.SingleAsync(g => g.Id == 1)).IsEnabled = false;
            app.Clock.Now = (await db.ClassWaitlistHolds.SingleAsync()).ExpiresAt.AddHours(1);
            await db.SaveChangesAsync();
        }
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        using var response = await StatusPost(client, StatusPayload(attempt, "delivered"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var checkScope = Scope(app, out var check);
        Assert.Equal((ClassWaitlistDispatchEvidence)3, (await check.ClassWaitlistNotices.SingleAsync()).DeliveryEvidence);
        Assert.Equal(0, await ProcessDispatchAsync(app, new DispatchFake()));
        Assert.Empty(await check.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task Status_ProviderIdentifierAlreadyBoundToOtherAttemptCannotBeAdopted()
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        Guid secondOffer;
        using (var scope = Scope(app, out var db))
        {
            var secondClass = Guid.NewGuid();
            db.GymClassSessions.Add(new GymClassSession { Id = secondClass, GymId = 1, TrainerAccountId = "Trainer", Name = "Synthetic second",
                StartsAt = StartInstant.AddDays(1), EndsAt = StartInstant.AddDays(1).AddHours(1), Capacity = 1, Revision = Guid.NewGuid() });
            await db.SaveChangesAsync();
            await SeedQueueAsync(app, secondClass, 3);
            Assert.Equal(1, await ReconcileAsync(app, secondClass));
            secondOffer = await db.ClassWaitlistHolds.Where(h => h.ClassId == secondClass).Select(h => h.Id).SingleAsync();
        }
        var second = await BeginStatusAttempt(app);
        using (var scope = Scope(app, out var db))
        {
            var service = new ClassWaitlistDispatchStatusService(new ClassScheduleRepository(db, app.Clock));
            Assert.True(await service.RecordAsync(1, new ClassWaitlistDispatchStatusRequest(attempt, "111", "222", "wamid.status", "sent"), default));
            Assert.False(await service.RecordAsync(1, new ClassWaitlistDispatchStatusRequest(second, "111", "222", "wamid.status", "read"), default));
        }
        using var finalScope = Scope(app, out var finalDb);
        var first = await finalDb.ClassWaitlistNotices.SingleAsync(n => n.LeaseId == attempt);
        var later = await finalDb.ClassWaitlistNotices.SingleAsync(n => n.OfferId == secondOffer);
        Assert.Equal(ClassWaitlistDispatchEvidence.Sent, first.DeliveryEvidence);
        Assert.False(first.StatusConflict);
        Assert.Null(later.StatusMessageId);
        Assert.Equal(ClassWaitlistDispatchEvidence.None, later.DeliveryEvidence);
        Assert.True(later.StatusConflict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Status_SaveFailureRollsBackEvidenceAndExactReplayCanRecover(bool afterSave)
    {
        await using var app = await NoticeFixtureAsync();
        var attempt = await BeginStatusAttempt(app);
        using (var scope = Scope(app, out var db))
        await using (var failing = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlite(db.Database.GetDbConnection()).AddInterceptors(new StatusSaveFailure(afterSave)).Options))
        {
            var service = new ClassWaitlistDispatchStatusService(new ClassScheduleRepository(failing, app.Clock));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.RecordAsync(1,
                new ClassWaitlistDispatchStatusRequest(attempt, "111", "222", "wamid.status", "read"), default));
        }
        using (var scope = Scope(app, out var db))
        {
            var notice = await db.ClassWaitlistNotices.SingleAsync();
            Assert.Null(notice.StatusMessageId);
            Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
            Assert.Equal(ClassWaitlistNoticeState.DispatchStarted, notice.State);
        }
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        using var response = await StatusPost(client, StatusPayload(attempt, "read"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var finalScope = Scope(app, out var finalDb);
        Assert.Equal((ClassWaitlistDispatchEvidence)7, (await finalDb.ClassWaitlistNotices.SingleAsync()).DeliveryEvidence);
        Assert.Equal(0, await ProcessDispatchAsync(app, new DispatchFake()));
    }

    [Fact]
    public async Task Status_PendingNoticeCannotBeResurrectedByInventedAttemptReference()
    {
        await using var app = await NoticeFixtureAsync();
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        using var response = await StatusPost(client, StatusPayload(Guid.NewGuid(), "read"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = Scope(app, out var db);
        var notice = await db.ClassWaitlistNotices.SingleAsync();
        Assert.Equal(ClassWaitlistNoticeState.Pending, notice.State);
        Assert.Null(notice.LeaseId);
        Assert.Null(notice.DispatchWabaId);
        Assert.Equal(0, notice.Attempts);
        Assert.Equal(ClassWaitlistDispatchEvidence.None, notice.DeliveryEvidence);
    }

    private sealed class StatusSaveFailure : SaveChangesInterceptor
    {
        private readonly bool afterSave;
        public StatusSaveFailure(bool afterSave) { this.afterSave = afterSave; }
        private static bool HasEvidence(DbContext? context) => context!.ChangeTracker.Entries<ClassWaitlistNotice>()
            .Any(entry => entry.Entity.DeliveryEvidence != ClassWaitlistDispatchEvidence.None);
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!afterSave && HasEvidence(eventData.Context)) throw new InvalidOperationException("Synthetic status save failure");
            return ValueTask.FromResult(result);
        }
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (afterSave && HasEvidence(eventData.Context)) throw new InvalidOperationException("Synthetic status save failure");
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task Status_MalformedLaterStatusPrevalidatesBeforeConsumingSignedText()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = Scope(app, out var db);
        var revision = (await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "Student")).Revision;
        var challenge = (await new BLL.WaitlistWhatsAppService(new global::DAL.Repositories.Implementation.WaitlistWhatsAppRepository(db, app.Clock), app.Clock)
            .StartAsync(1, "Student", revision, new BLL.DTOs.Classes.WaitlistWhatsAppStartRequest(SyntheticSender, true), default)).Challenge;
        await using var factory = StatusFactory(app);
        using var client = StatusClient(factory);
        var payload = JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { new { id = "111", changes = new[] {
            new { field = "messages", value = new { metadata = new { phone_number_id = "222" }, messages = new[] {
                new { type = "text", from = SyntheticSender[1..], text = new { body = challenge } } }, statuses = new object[] { 42 } } } } } } });
        using var response = await StatusPost(client, payload);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        db.ChangeTracker.Clear();
        Assert.Null((await db.WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt);
    }

    private static WebApplicationFactory<Program> StatusFactory(PaymentHttpApp app, bool handler = true) => app.Factory.WithWebHostBuilder(builder => builder
        .UseSetting("MetaWhatsApp:Enabled", "true").UseSetting("MetaWhatsApp:AppSecret", "synthetic-status-secret")
        .UseSetting("MetaWhatsApp:VerifyToken", "synthetic-token")
        .UseSetting("MetaWhatsApp:Recipients:0:WabaId", "111").UseSetting("MetaWhatsApp:Recipients:0:PhoneNumberId", "222")
        .UseSetting("MetaWhatsApp:Recipients:0:GymId", "1")
        .ConfigureServices(services =>
        {
            if (handler) services.AddScoped<IClassWaitlistDispatchStatusService, ClassWaitlistDispatchStatusService>();
        }));

    private static string StatusPayload(Guid attempt, string status, string id = "wamid.status", string waba = "111", string phone = "222") =>
        JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { new { id = waba, changes = new[] {
            new { field = "messages", value = new { metadata = new { phone_number_id = phone }, statuses = new[] {
                new { id, status, biz_opaque_callback_data = attempt.ToString("N"), recipient_id = "ignored", timestamp = "0" } } } } } } } });

    private static async Task<Guid> BeginStatusAttempt(PaymentHttpApp app, bool fenced = true)
    {
        using var scope = Scope(app, out var db);
        var repository = new ClassScheduleRepository(db, app.Clock);
        var binding = Assert.IsType<ClassWaitlistDispatchBinding>(await repository.ReadWaitlistDispatchAsync(1, default));
        return (await repository.BeginWaitlistDispatchAsync(binding, true, default,
            fenced ? new ClassWaitlistDispatchIdentity("111", "222") : null))!.Value;
    }

    private static HttpClient StatusClient(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> StatusPost(HttpClient client, string body, bool validSignature = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/meta/whatsapp")
        { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("synthetic-status-secret"), Encoding.UTF8.GetBytes(validSignature ? body : body + " "))));
        return await client.SendAsync(request);
    }
}
