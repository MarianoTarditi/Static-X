using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using DAL;
using Entity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string SyntheticReminderToken = "synthetic-reminder-token";
    private const string SyntheticWebhookSecret = "synthetic-webhook-secret";

    [Fact]
    public async Task ReminderDelivery_SendsOnceWithFrozenSenderAndNeverResends()
    {
        var transport = new ReminderTransportFake();
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        var id = await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await payments.ProcessReminderAttemptsAsync(1, default);
        await payments.ProcessReminderAttemptsAsync(1, default);

        var call = Assert.Single(transport.Calls);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal((1, SyntheticReminderPhone, attempt.DeliveryReference), call);
        Assert.Equal(id, attempt.SimulationId);
        Assert.Equal(FeeReminderAttemptState.ProviderAccepted, attempt.State);
        Assert.Equal("wamid.reminder", attempt.ProviderMessageId);
        Assert.Equal(("111", "222"), (attempt.SenderWabaId, attempt.SenderPhoneNumberId));
        Assert.Equal(app.Clock.Now, attempt.StartedAt);
        Assert.Equal(app.Clock.Now, attempt.CompletedAt);
        var activity = await admin.GetStringAsync(ReminderActivityPath + "?status=accepted");
        Assert.Contains("\"status\":\"accepted\"", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("wamid", activity, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticReminderPhone[1..], activity, StringComparison.Ordinal);
        Assert.DoesNotContain(attempt.DeliveryReference.ToString("N"), activity, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("rejected", FeeReminderAttemptState.ProviderRejected)]
    [InlineData("ambiguous", FeeReminderAttemptState.DispatchAmbiguous)]
    [InlineData("acceptedWithoutId", FeeReminderAttemptState.DispatchAmbiguous)]
    [InlineData("throws", FeeReminderAttemptState.DispatchAmbiguous)]
    public async Task ReminderDelivery_RecordsFinalNonAcceptanceWithoutRetry(string response, FeeReminderAttemptState expected)
    {
        var transport = new ReminderTransportFake
        {
            Respond = _ => response switch
            {
                "rejected" => Task.FromResult<(FeeReminderDeliveryOutcome, string?)>((FeeReminderDeliveryOutcome.Rejected, "ignored")),
                "ambiguous" => Task.FromResult<(FeeReminderDeliveryOutcome, string?)>((FeeReminderDeliveryOutcome.Ambiguous, null)),
                "acceptedWithoutId" => Task.FromResult<(FeeReminderDeliveryOutcome, string?)>((FeeReminderDeliveryOutcome.Accepted, null)),
                _ => Task.FromException<(FeeReminderDeliveryOutcome, string?)>(new HttpRequestException("Synthetic transport failure."))
            }
        };
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await payments.ProcessReminderAttemptsAsync(1, default);
        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Single(transport.Calls);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(expected, attempt.State);
        Assert.Null(attempt.ProviderMessageId);
        Assert.Equal(app.Clock.Now, attempt.CompletedAt);
        Assert.Equal("111", attempt.SenderWabaId);
        var filter = expected == FeeReminderAttemptState.ProviderRejected ? "rejected" : "ambiguous";
        var page = (await admin.GetFromJsonAsync<ReminderActivityResponse>($"{ReminderActivityPath}?status={filter}"))!;
        Assert.Equal(filter, Assert.Single(page.Items).Status);

        if (expected != FeeReminderAttemptState.ProviderRejected) return;
        await using var factory = StatusFactory(app, handler: false);
        using var client = StatusClient(factory);
        using var callback = await StatusPost(client, ReminderStatusPayload(FeeReminderCallbackReference.Format(attempt.DeliveryReference), "sent"));
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        var marked = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.True(marked.StatusConflict);
        Assert.Equal(FeeReminderAttemptState.ProviderRejected, marked.State);
        Assert.Single(transport.Calls);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(429)]
    public async Task ReminderDelivery_ProviderUnavailableReleasesTheUnsentAttemptAndStopsTheGymBatch(int status)
    {
        var responses = new Queue<int>([status, 200]);
        var requests = 0;
        using var transport = new MetaWhatsAppFeeReminderTransport(FeeReminderDeliveryOptions.Load(ReminderDeliveryConfiguration())!,
            () => new ReminderHttpFake((_, _) =>
            {
                requests++;
                var code = responses.Count > 0 ? responses.Dequeue() : 500;
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code)
                {
                    Content = new StringContent(code == 200 ? "{\"messages\":[{\"id\":\"wamid.retry\"}]}" : "{}", Encoding.UTF8,
                        "application/json")
                });
            }));
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await payments.ProcessReminderAttemptsAsync(1, default);

        // Without the stop the released attempt would be reclaimed and resent within the same sweep.
        Assert.Equal(1, requests);
        var released = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.Pending, released.State);
        Assert.Null(released.ProviderMessageId);
        Assert.Null(released.StatusMessageId);
        Assert.Null(released.StartedAt);
        Assert.Null(released.CompletedAt);
        Assert.Null(released.SenderWabaId);
        Assert.Null(released.SenderPhoneNumberId);

        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Equal(2, requests);
        var accepted = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.ProviderAccepted, accepted.State);
        Assert.Equal("wamid.retry", accepted.ProviderMessageId);
        Assert.Equal(released.DeliveryReference, accepted.DeliveryReference);
    }

    [Fact]
    public async Task ReminderDelivery_OtherClientErrorsRemainFinalRejections()
    {
        var requests = 0;
        using var transport = new MetaWhatsAppFeeReminderTransport(FeeReminderDeliveryOptions.Load(ReminderDeliveryConfiguration())!,
            () => new ReminderHttpFake((_, _) =>
            {
                requests++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") });
            }));
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await payments.ProcessReminderAttemptsAsync(1, default);
        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Equal(1, requests);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.ProviderRejected, attempt.State);
        Assert.Null(attempt.ProviderMessageId);
    }

    [Fact]
    public async Task ReminderDelivery_ProviderUnavailableWithAMessageIdIsNeverReleased()
    {
        var transport = new ReminderTransportFake
        {
            Respond = _ => Task.FromResult<(FeeReminderDeliveryOutcome, string?)>((FeeReminderDeliveryOutcome.ProviderUnavailable, "wamid.odd"))
        };
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await payments.ProcessReminderAttemptsAsync(1, default);
        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Single(transport.Calls);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.DispatchAmbiguous, attempt.State);
        Assert.Null(attempt.ProviderMessageId);
    }

    [Fact]
    public async Task ReminderDelivery_CallerCancellationLeavesTheStartedAttemptUncertainForever()
    {
        using var cancellation = new CancellationTokenSource();
        var transport = new ReminderTransportFake
        {
            Respond = token =>
            {
                cancellation.Cancel();
                return Task.FromCanceled<(FeeReminderDeliveryOutcome, string?)>(token);
            }
        };
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => payments.ProcessReminderAttemptsAsync(1, cancellation.Token));
        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Single(transport.Calls);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.Uncertain, attempt.State);
        Assert.Equal(("111", "222"), (attempt.SenderWabaId, attempt.SenderPhoneNumberId));
        Assert.NotNull(attempt.StartedAt);
        Assert.Null(attempt.CompletedAt);
        Assert.Null(attempt.ProviderMessageId);
    }

    [Theory]
    [InlineData(true, 1, FeeReminderAttemptState.RecipientUnavailable)]
    [InlineData(false, 2, FeeReminderAttemptState.Pending)]
    public async Task ReminderDelivery_SkipsUnreadableRecipientsAndGymsWithoutSender(bool unreadable, int senderGym,
        FeeReminderAttemptState expected)
    {
        var transport = new ReminderTransportFake { SenderGym = senderGym };
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student, unreadable);
        using var scope = Scope(app, out var db);

        await scope.ServiceProvider.GetRequiredService<IPaymentService>().ProcessReminderAttemptsAsync(1, default);

        Assert.Empty(transport.Calls);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(expected, attempt.State);
        Assert.Null(attempt.SenderWabaId);
        Assert.Null(attempt.StartedAt);
    }

    [Fact]
    public async Task ReminderStatus_RoutesPrefixedReferencesAndAccumulatesEvidenceIdempotently()
    {
        var transport = new ReminderTransportFake();
        await using var app = await PaymentHttpApp.CreateAsync(reminderTransport: transport);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using (var scope = Scope(app, out _))
            await scope.ServiceProvider.GetRequiredService<IPaymentService>().ProcessReminderAttemptsAsync(1, default);
        using var check = Scope(app, out var db);
        var reference = (await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync()).DeliveryReference;
        await using var factory = StatusFactory(app, handler: false);
        using var client = StatusClient(factory);

        async Task<FeeReminderAttempt> Post(string payload)
        {
            using var response = await StatusPost(client, payload);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        }

        var prefixed = FeeReminderCallbackReference.Format(reference);
        var unrelated = await Post(ReminderStatusPayload(reference.ToString("N"), "delivered"));
        Assert.Equal(FeeReminderDeliveryEvidence.None, unrelated.DeliveryEvidence);
        var foreignPair = await Post(ReminderStatusPayload(prefixed, "delivered", waba: "999"));
        Assert.Equal(FeeReminderDeliveryEvidence.None, foreignPair.DeliveryEvidence);

        var delivered = await Post(ReminderStatusPayload(prefixed, "delivered"));
        Assert.Equal(FeeReminderDeliveryEvidence.Sent | FeeReminderDeliveryEvidence.Delivered, delivered.DeliveryEvidence);
        Assert.Equal("wamid.reminder", delivered.StatusMessageId);
        var replay = await Post(ReminderStatusPayload(prefixed, "delivered"));
        Assert.Equal(delivered.DeliveryEvidence, replay.DeliveryEvidence);
        var read = await Post(ReminderStatusPayload(prefixed, "read"));
        Assert.Equal((FeeReminderDeliveryEvidence)7, read.DeliveryEvidence);
        Assert.False(read.StatusConflict);
        var page = (await admin.GetFromJsonAsync<ReminderActivityResponse>(ReminderActivityPath + "?status=accepted"))!;
        Assert.Equal("read", Assert.Single(page.Items).DeliveryEvidence);

        var conflicting = await Post(ReminderStatusPayload(prefixed, "failed", id: "wamid.other"));
        Assert.True(conflicting.StatusConflict);
        Assert.Equal((FeeReminderDeliveryEvidence)7, conflicting.DeliveryEvidence);
        Assert.Equal("wamid.reminder", conflicting.StatusMessageId);
        Assert.Equal(FeeReminderAttemptState.ProviderAccepted, conflicting.State);
        page = (await admin.GetFromJsonAsync<ReminderActivityResponse>(ReminderActivityPath + "?status=accepted"))!;
        Assert.Equal("conflict", Assert.Single(page.Items).DeliveryEvidence);

        using (var scope = Scope(app, out _))
            await scope.ServiceProvider.GetRequiredService<IPaymentService>().ProcessReminderAttemptsAsync(1, default);
        Assert.Single(transport.Calls);
    }

    [Fact]
    public async Task ReminderAttempt_StorageRejectsProviderStatesWithoutAFrozenSender()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = Scope(app, out var db);
        var day = new DateOnly(2026, 12, 6);
        db.Add(new FeeReminderAttempt
        {
            PaymentId = 1, VerificationBinding = "fixture", State = FeeReminderAttemptState.ProviderAccepted, CompletedAt = app.Clock.Now,
            ProviderMessageId = "wamid.fixture",
            Simulation = new FeeReminderSimulation { GymId = 1, StudentId = 1, StudentName = "Ana", Phase = "due", BusinessDate = day,
                DueOn = day, DeliveryStatus = "eligible" }
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task ReminderTransport_MapsMetaResponsesAndSendsOnlyThePrefixedReference()
    {
        var reference = Guid.NewGuid();
        string? body = null;
        HttpRequestMessage? captured = null;
        var status = HttpStatusCode.OK;
        using var transport = new MetaWhatsAppFeeReminderTransport(FeeReminderDeliveryOptions.Load(ReminderDeliveryConfiguration())!,
            () => new ReminderHttpFake(async (request, token) =>
            {
                captured = request;
                body = await request.Content!.ReadAsStringAsync(token);
                return new HttpResponseMessage(status)
                {
                    Content = new StringContent(status == HttpStatusCode.OK ? "{\"messages\":[{\"id\":\"wamid.accepted\"}]}" : "{}",
                        Encoding.UTF8, "application/json")
                };
            }));

        Assert.Null(transport.SendingIdentityFor(2));
        var identity = transport.SendingIdentityFor(1)!;
        Assert.Equal(("111", "222"), (identity.WabaId, identity.PhoneNumberId));
        Assert.Equal((FeeReminderDeliveryOutcome.Accepted, "wamid.accepted"),
            await transport.SendAsync(1, SyntheticReminderPhone, reference, default));
        Assert.Equal("https://graph.facebook.com/v21.0/222/messages", captured!.RequestUri!.ToString());
        Assert.Equal(("Bearer", SyntheticReminderToken), (captured.Headers.Authorization!.Scheme, captured.Headers.Authorization.Parameter));
        using (var document = JsonDocument.Parse(body!))
        {
            var root = document.RootElement;
            Assert.Equal("fr-" + reference.ToString("N"), root.GetProperty("biz_opaque_callback_data").GetString());
            Assert.Equal(SyntheticReminderPhone[1..], root.GetProperty("to").GetString());
            Assert.Equal("cuota_recordatorio", root.GetProperty("template").GetProperty("name").GetString());
            Assert.Equal("es_AR", root.GetProperty("template").GetProperty("language").GetProperty("code").GetString());
            Assert.False(root.GetProperty("template").TryGetProperty("components", out _));
        }

        status = HttpStatusCode.BadRequest;
        Assert.Equal((FeeReminderDeliveryOutcome.Rejected, null), await transport.SendAsync(1, SyntheticReminderPhone, reference, default));
        status = HttpStatusCode.InternalServerError;
        Assert.Equal((FeeReminderDeliveryOutcome.Ambiguous, null), await transport.SendAsync(1, SyntheticReminderPhone, reference, default));
        captured = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            transport.SendAsync(1, SyntheticReminderPhone, reference, new CancellationToken(true)));
        Assert.Null(captured);
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.SendAsync(2, SyntheticReminderPhone, reference, default));
    }

    [Fact]
    public void ReminderCallbackReference_AcceptsOnlyTheCanonicalPrefixedForm()
    {
        var reference = Guid.NewGuid();
        Assert.True(FeeReminderCallbackReference.TryParse(FeeReminderCallbackReference.Format(reference), out var parsed));
        Assert.Equal(reference, parsed);
        foreach (var value in new[] { null, reference.ToString("N"), "fr-" + reference.ToString("N").ToUpperInvariant(),
                     "fr-" + reference.ToString("D"), "fr-" + Guid.Empty.ToString("N"), "xx-" + reference.ToString("N") })
            Assert.False(FeeReminderCallbackReference.TryParse(value, out _));
    }

    [Theory]
    [InlineData("FeeReminderDelivery:Enabled", "maybe", "Enabled")]
    [InlineData("FeeReminderDelivery:AccessToken", "", "AccessToken")]
    [InlineData("FeeReminderDelivery:GraphVersion", "latest", "GraphVersion")]
    [InlineData("FeeReminderDelivery:TemplateName", "Recordatorio", "TemplateName")]
    [InlineData("FeeReminderDelivery:TemplateLanguage", "en_US", "TemplateLanguage")]
    [InlineData("FeeReminderDelivery:Senders:0:PhoneNumberId", "abc", "Senders")]
    [InlineData("MetaWhatsApp:Recipients:0:GymId", "2", "Senders")]
    public void ReminderDeliveryOptions_FailClosedWithoutEchoingValues(string key, string value, string reportedKey)
    {
        var configuration = ReminderDeliveryConfiguration((key, value));
        var error = Assert.Throws<InvalidOperationException>(() => FeeReminderDeliveryOptions.Load(configuration));
        Assert.Contains("FeeReminderDelivery:" + reportedKey, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticReminderToken, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MetaWhatsApp:Enabled", "", "MetaWhatsApp:Enabled")]
    [InlineData("MetaWhatsApp:Enabled", "false", "MetaWhatsApp:Enabled")]
    [InlineData("MetaWhatsApp:AppSecret", "", "MetaWhatsApp:AppSecret")]
    [InlineData("MetaWhatsApp:AppSecret", " ", "MetaWhatsApp:AppSecret")]
    [InlineData("MetaWhatsApp:VerifyToken", "", "MetaWhatsApp:VerifyToken")]
    [InlineData("FeeReminderSimulations:GymIds:0", "2", "FeeReminderSimulations:GymIds")]
    [InlineData("FeeReminderSimulations:GymIds:0", "", "FeeReminderSimulations:GymIds")]
    public void ReminderDeliveryOptions_RequireTheWebhookAndASweptGymForEverySender(string key, string value, string reportedKey)
    {
        var configuration = ReminderDeliveryConfiguration((key, value));
        var error = Assert.Throws<InvalidOperationException>(() => FeeReminderDeliveryOptions.Load(configuration));
        Assert.StartsWith(reportedKey + " is missing or invalid", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticReminderToken, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticWebhookSecret, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReminderDeliveryOptions_AreDisabledByDefaultAndValidWhenComplete()
    {
        Assert.Null(FeeReminderDeliveryOptions.Load(new ConfigurationBuilder().Build()));
        Assert.Null(FeeReminderDeliveryOptions.Load(ReminderDeliveryConfiguration(("FeeReminderDelivery:Enabled", "false"))));
        var options = FeeReminderDeliveryOptions.Load(ReminderDeliveryConfiguration())!;
        var sender = Assert.Single(options.Senders);
        Assert.Equal((1, "111", "222"), (sender.GymId, sender.WabaId, sender.PhoneNumberId));
        Assert.Equal(("v21.0", "cuota_recordatorio", "es_AR"), (options.GraphVersion, options.TemplateName, options.TemplateLanguage));
    }

    [Fact]
    public void ReminderDeliveryComposition_KeepsTheSimulatorUnlessExplicitlyEnabled()
    {
        using (var disabled = ReminderHost())
        {
            Assert.Null(disabled.Services.GetService<IFeeReminderDeliveryTransport>());
            Assert.IsType<LocalFeeReminderDeliverySimulator>(disabled.Services.GetRequiredService<IFeeReminderDeliverySimulator>());
        }

        using (var enabled = ReminderHost(ReminderDeliverySettings()))
        {
            var transport = Assert.IsType<MetaWhatsAppFeeReminderTransport>(enabled.Services.GetRequiredService<IFeeReminderDeliveryTransport>());
            Assert.Equal("222", transport.SendingIdentityFor(1)!.PhoneNumberId);
        }

        var invalid = ReminderDeliverySettings();
        invalid["FeeReminderDelivery:TemplateLanguage"] = "";
        using var broken = ReminderHost(invalid);
        var error = Assert.ThrowsAny<Exception>(() => broken.Services);
        while (error is not InvalidOperationException && error.InnerException is not null) error = error.InnerException;
        Assert.Contains("FeeReminderDelivery:TemplateLanguage", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticReminderToken, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ReminderDeliveryMigration_BackfillsReferencesAndRefusesPopulatedRollback()
    {
        using var context = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        var assembly = context.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(assembly.Migrations["20261215022151_AddFeeReminderDelivery"], context.Database.ProviderName!);
        var up = migration.UpOperations.ToList();
        Assert.DoesNotContain(up, operation => operation is DropTableOperation or DropColumnOperation or DeleteDataOperation);
        var reference = Assert.Single(up.OfType<AddColumnOperation>(), operation => operation.Name == "DeliveryReference");
        Assert.True(reference.IsNullable);
        var backfill = Assert.Single(up.OfType<SqlOperation>());
        Assert.Contains("NEWID()", backfill.Sql, StringComparison.Ordinal);
        Assert.True(up.IndexOf(reference) < up.IndexOf(backfill));
        var required = Assert.Single(up.OfType<AlterColumnOperation>());
        Assert.False(required.IsNullable);
        Assert.True(up.IndexOf(backfill) < up.IndexOf(required));
        Assert.Equal(new[] { "CK_FeeReminderAttempts_Delivery", "CK_FeeReminderAttempts_State" },
            up.OfType<AddCheckConstraintOperation>().Select(operation => operation.Name).Order(StringComparer.Ordinal));
        var indexes = up.OfType<CreateIndexOperation>().ToArray();
        Assert.All(indexes, index => Assert.True(index.IsUnique));
        Assert.Contains(indexes, index => index.Name == "IX_FeeReminderAttempts_DeliveryReference" && index.Filter is null);
        Assert.Contains(indexes, index => index.Filter == "[StatusMessageId] IS NOT NULL");
        var guard = Assert.IsType<SqlOperation>(migration.DownOperations[0]);
        Assert.Contains("THROW", guard.Sql, StringComparison.Ordinal);
        var script = context.GetService<IMigrator>().GenerateScript("20261214013245_AddStudentDniLookup", "20261215022151_AddFeeReminderDelivery");
        Assert.Contains("NEWID()", script, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP TABLE", script, StringComparison.Ordinal);
    }

    private static Dictionary<string, string?> ReminderDeliverySettings() => new()
    {
        ["FeeReminderDelivery:Enabled"] = "true",
        ["FeeReminderDelivery:GraphVersion"] = "v21.0",
        ["FeeReminderDelivery:TemplateName"] = "cuota_recordatorio",
        ["FeeReminderDelivery:TemplateLanguage"] = "es_AR",
        ["FeeReminderDelivery:AccessToken"] = SyntheticReminderToken,
        ["FeeReminderDelivery:Senders:0:GymId"] = "1",
        ["FeeReminderDelivery:Senders:0:WabaId"] = "111",
        ["FeeReminderDelivery:Senders:0:PhoneNumberId"] = "222",
        ["MetaWhatsApp:Recipients:0:WabaId"] = "111",
        ["MetaWhatsApp:Recipients:0:PhoneNumberId"] = "222",
        ["MetaWhatsApp:Recipients:0:GymId"] = "1",
        ["MetaWhatsApp:Enabled"] = "true",
        ["MetaWhatsApp:AppSecret"] = SyntheticWebhookSecret,
        ["MetaWhatsApp:VerifyToken"] = SyntheticWebhookSecret,
        ["FeeReminderSimulations:GymIds:0"] = "1"
    };

    private static IConfiguration ReminderDeliveryConfiguration(params (string Key, string Value)[] overrides)
    {
        var settings = ReminderDeliverySettings();
        foreach (var (key, value) in overrides) settings[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    private static WebApplicationFactory<Program> ReminderHost(Dictionary<string, string?>? settings = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Static-X", "Server=unused;Database=unused;Integrated Security=true")
                .UseSetting("Activation:KeyRingPath", "")
                .ConfigureServices(services => services.RemoveAll<IHostedService>());
            foreach (var (key, value) in settings ?? []) builder.UseSetting(key, value);
        });

    private static string ReminderStatusPayload(string callbackData, string status, string id = "wamid.reminder", string waba = "111",
        string phone = "222") =>
        JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { new { id = waba, changes = new[] {
            new { field = "messages", value = new { metadata = new { phone_number_id = phone }, statuses = new[] {
                new { id, status, biz_opaque_callback_data = callbackData, recipient_id = "ignored", timestamp = "0" } } } } } } } });

    private sealed class ReminderTransportFake : IFeeReminderDeliveryTransport
    {
        public int SenderGym { get; init; } = 1;
        public Func<CancellationToken, Task<(FeeReminderDeliveryOutcome, string?)>> Respond { get; init; } =
            _ => Task.FromResult<(FeeReminderDeliveryOutcome, string?)>((FeeReminderDeliveryOutcome.Accepted, "wamid.reminder"));
        public List<(int Gym, string Recipient, Guid Reference)> Calls { get; } = [];

        public FeeReminderSendingIdentity? SendingIdentityFor(int gymId) => gymId == SenderGym ? new FeeReminderSendingIdentity("111", "222") : null;

        public async Task<(FeeReminderDeliveryOutcome Outcome, string? MessageId)> SendAsync(int gymId, string recipient,
            Guid deliveryReference, CancellationToken cancellationToken)
        {
            Calls.Add((gymId, recipient, deliveryReference));
            return await Respond(cancellationToken);
        }
    }

    private sealed class ReminderHttpFake : HttpClientHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond;
        public ReminderHttpFake(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) { this.respond = respond; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}
