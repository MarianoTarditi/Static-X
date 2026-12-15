using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BLL;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Static_X.Tests;

public sealed class MetaWhatsAppWebhookTests
{
    private const string Path = "/api/webhooks/meta/whatsapp";
    private const string Secret = "synthetic-app-secret-not-a-credential";
    private const string Sender = "+9990000000001";

    private static WebApplicationFactory<Program> Enabled(PaymentHttpApp app, string gym = "1", string secret = Secret) =>
        app.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("MetaWhatsApp:Enabled", "true")
            .UseSetting("MetaWhatsApp:AppSecret", secret)
            .UseSetting("MetaWhatsApp:VerifyToken", "synthetic-subscription-token")
            .UseSetting("MetaWhatsApp:Recipients:0:WabaId", "111")
            .UseSetting("MetaWhatsApp:Recipients:0:PhoneNumberId", "222")
            .UseSetting("MetaWhatsApp:Recipients:0:GymId", gym));

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static string Payload(string code, string waba = "111", string phone = "222", string sender = "9990000000001", string type = "text") =>
        JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { new { id = waba, changes = new[] {
            new { field = "messages", value = new { metadata = new { phone_number_id = phone }, messages = new[] {
                new { from = sender, type, text = new { body = code } } } } } } } } });

    private static async Task<HttpResponseMessage> Post(HttpClient client, string body, string? signatureBody = null, bool signed = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
        if (signed) request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexString(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(signatureBody ?? body))).ToLowerInvariant());
        return await client.SendAsync(request);
    }

    private static async Task<string> Challenge(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var revision = (await db.GymMemberships.SingleAsync(m => m.GymId == 1 && m.AccountId == "Student")).Revision;
        return (await new WaitlistWhatsAppService(new WaitlistWhatsAppRepository(db, app.Clock), app.Clock)
            .StartAsync(1, "Student", revision, new WaitlistWhatsAppStartRequest(Sender, true), default)).Challenge;
    }

    private static async Task AssertConsent(PaymentHttpApp app, bool verified)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var consent = await db.WaitlistWhatsAppConsents.SingleAsync();
        Assert.Equal(verified, consent.VerifiedAt is not null);
        Assert.Equal(verified, consent.ChallengeDigest is null);
        Assert.Empty(await db.ClassBookings.ToArrayAsync());
    }

    [Fact]
    public async Task Disabled_DefaultRejectsGetAndPostWithoutDatabaseCommands()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var client = Client(app.Factory);
        app.Fault.Commands.Clear();
        using var get = await client.GetAsync(Path + "?hub.mode=subscribe&hub.verify_token=synthetic&hub.challenge=123");
        using var post = await Post(client, "{}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, get.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, post.StatusCode);
        Assert.True(post.Headers.CacheControl?.NoStore);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData("subscribe", "synthetic-subscription-token", "123", 200)]
    [InlineData("subscribe", "wrong", "123", 403)]
    [InlineData("other", "synthetic-subscription-token", "123", 403)]
    [InlineData("subscribe", "synthetic-subscription-token", "", 403)]
    public async Task Handshake_RequiresExactTokenModeAndBoundedChallenge(string mode, string token, string challenge, int status)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        app.Fault.Commands.Clear();
        using var response = await client.GetAsync(Path + $"?hub.mode={mode}&hub.verify_token={token}&hub.challenge={challenge}");
        Assert.Equal(status, (int)response.StatusCode);
        if (status == 200) Assert.Equal(challenge, await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Signature_MissingOrChangedExactBytesRejectBeforeParsingAndPersistence(bool signed, bool changed)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        await using var factory = Enabled(app);
        using var client = Client(factory);
        app.Fault.Commands.Clear();
        var body = Payload(code);
        using var response = await Post(client, changed ? body + " " : "not-json", body, signed);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
        await AssertConsent(app, false);
    }

    [Fact]
    public async Task FeeReminderCode_RequiresSignedScopedSenderAndIsConsumedOnce()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        const string route = "/api/student/me/fee-reminder-consent";
        const string phone = "+9990000000001";
        using var noConsent = await app.PostAsync(student, route + "/verification", new { phone });
        Assert.Equal(HttpStatusCode.Conflict, noConsent.StatusCode);
        var csrf = (await student.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var grant = new HttpRequestMessage(HttpMethod.Put, route);
        grant.Headers.Add("X-CSRF-TOKEN", csrf);
        using var consent = await student.SendAsync(grant);
        consent.EnsureSuccessStatusCode();
        using var issued = await app.PostAsync(student, route + "/verification", new { phone });
        issued.EnsureSuccessStatusCode();
        var proof = (await issued.Content.ReadFromJsonAsync<BLL.DTOs.Payments.FeeReminderChallengeResponse>())!;
        Assert.StartsWith("CUOTA ", proof.Message);

        await using var factory = Enabled(app);
        using var webhook = Client(factory);
        using var wrongSender = await Post(webhook, Payload(proof.Message, sender: "9990000000002"));
        Assert.Equal(HttpStatusCode.OK, wrongSender.StatusCode);
        Assert.False((await student.GetFromJsonAsync<BLL.DTOs.Payments.FeeReminderConsentResponse>(route))!.IsVerified);
        using var verified = await Post(webhook, Payload(proof.Message));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.True((await student.GetFromJsonAsync<BLL.DTOs.Payments.FeeReminderConsentResponse>(route))!.IsVerified);
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        using var replay = await Post(webhook, Payload(proof.Message));
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var stored = await db.Set<Entity.FeeReminderConsent>().SingleAsync();
        Assert.Equal(app.Clock.Now.AddMinutes(-1), stored.VerifiedAt);
        Assert.Null(stored.ChallengeDigest);
        var ciphertext = Assert.IsType<string>(stored.ProtectedRecipient);
        var protector = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("Static-X.FeeReminderRecipient.v1");
        Microsoft.AspNetCore.DataProtection.IDataProtector ForGym(string gym) => protector.CreateProtector(gym)
            .CreateProtector(stored.AccountId).CreateProtector(stored.StudentId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .CreateProtector(stored.MembershipRevision.ToString("N"));
        Assert.Equal(phone, ForGym("1").Unprotect(ciphertext));
        Assert.Throws<System.Security.Cryptography.CryptographicException>(() => ForGym("2").Unprotect(ciphertext));
        Assert.DoesNotContain(ciphertext, await student.GetStringAsync(route), StringComparison.Ordinal);

        using var replacement = await app.PostAsync(student, route + "/verification", new { phone });
        replacement.EnsureSuccessStatusCode();
        Assert.Null((await db.Set<Entity.FeeReminderConsent>().AsNoTracking().SingleAsync()).ProtectedRecipient);
        var replacementProof = (await replacement.Content.ReadFromJsonAsync<BLL.DTOs.Payments.FeeReminderChallengeResponse>())!;
        using var reverified = await Post(webhook, Payload(replacementProof.Message));
        reverified.EnsureSuccessStatusCode();
        Assert.NotNull((await db.Set<Entity.FeeReminderConsent>().AsNoTracking().SingleAsync()).ProtectedRecipient);
        using var revoke = new HttpRequestMessage(HttpMethod.Delete, route);
        revoke.Headers.Add("X-CSRF-TOKEN", csrf);
        using var revoked = await student.SendAsync(revoke);
        revoked.EnsureSuccessStatusCode();
        Assert.Null((await db.Set<Entity.FeeReminderConsent>().AsNoTracking().SingleAsync()).ProtectedRecipient);
        Assert.Empty(db.WaitlistWhatsAppConsents);
    }

    [Fact]
    public async Task SignedText_VerifiesStoredConsentAndReplayAcknowledgesWithoutChangingVerification()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        await using var factory = Enabled(app);
        using var client = Client(factory);
        using var first = await Post(client, Payload(code));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Empty(await first.Content.ReadAsStringAsync());
        await AssertConsent(app, true);
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        using var replay = await Post(client, Payload(code));
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Empty(await replay.Content.ReadAsStringAsync());
        using var scope = app.Factory.Services.CreateScope();
        Assert.Equal(app.Clock.Now.AddMinutes(-1), (await scope.ServiceProvider.GetRequiredService<StaticXDbContext>()
            .WaitlistWhatsAppConsents.SingleAsync()).VerifiedAt);
        Assert.Null(scope.ServiceProvider.GetService<BLL.Services.Interfaces.IClassWaitlistNoticeTransport>());
    }

    [Theory]
    [InlineData("333", "222", "9990000000001", "text", false)]
    [InlineData("111", "333", "9990000000001", "text", false)]
    [InlineData("111", "222", "9990000000002", "text", false)]
    [InlineData("111", "222", "9990000000001", "image", false)]
    [InlineData("111", "222", "9990000000001", "text", true)]
    public async Task AuthenticIrrelevantOrWrongSenderAndExpiredEvents_AcknowledgeWithoutGrant(string waba, string phone, string sender, string type, bool expired)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        if (expired) app.Clock.Now = app.Clock.Now.AddMinutes(10);
        await using var factory = Enabled(app);
        using var client = Client(factory);
        using var response = await Post(client, Payload(code, waba, phone, sender, type));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        await AssertConsent(app, false);
    }

    [Fact]
    public async Task ConfiguredGym_NotPayloadGymDeterminesConsentScope()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        await using var factory = Enabled(app, gym: "2");
        using var client = Client(factory);
        using var response = await Post(client, Payload(code).Replace("\"field\":", "\"gymId\":1,\"field\":"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertConsent(app, false);
    }

    [Fact]
    public async Task MalformedLaterEntry_PrevalidationPreventsPartialConsumption()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        await using var factory = Enabled(app);
        using var client = Client(factory);
        var body = Payload(code);
        body = body[..^2] + ",42]}";
        using var response = await Post(client, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertConsent(app, false);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InvalidConfiguration_FailsClosedWithoutDatabaseCommands(string secret)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app, secret: secret);
        using var client = Client(factory);
        app.Fault.Commands.Clear();
        using var response = await Post(client, "{}");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData("sha1=0000")]
    [InlineData("sha256=bad")]
    [InlineData("sha256=GGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGGG")]
    [InlineData("sha256=0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task InvalidSignatureShapes_RejectWithoutPersistence(string signature)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = new StringContent("not-json") };
        request.Headers.Add("X-Hub-Signature-256", signature);
        app.Fault.Commands.Clear();
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Fact]
    public async Task TransientVerifierFailure_ReturnsRetryableStatusAndRetryConsumesStoredChallenge()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var code = await Challenge(app);
        var fault = new VerificationFault();
        await using var enabled = Enabled(app);
        await using var factory = enabled.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IWaitlistWhatsAppVerifier>();
            services.AddScoped<IWaitlistWhatsAppVerifier>(provider => new RetryVerifier(
                new WaitlistWhatsAppVerifier(provider.GetRequiredService<global::DAL.Repositories.Interfaces.IWaitlistWhatsAppRepository>()), fault));
        }));
        using var client = Client(factory);
        using var failed = await Post(client, Payload(code));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        var error = await failed.Content.ReadAsStringAsync();
        Assert.DoesNotContain(Sender, error);
        Assert.DoesNotContain(code, error);
        Assert.DoesNotContain("synthetic internal failure", error);
        await AssertConsent(app, false);
        using var retry = await Post(client, Payload(code));
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        await AssertConsent(app, true);
        Assert.Equal(2, fault.Attempts);
    }

    [Theory]
    [InlineData("statuses")]
    [InlineData("ordinary-text")]
    [InlineData("other-object")]
    public async Task AuthenticIrrelevantEvents_DoNotOpenPersistenceScope(string kind)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        var body = kind switch
        {
            "statuses" => "{\"object\":\"whatsapp_business_account\",\"entry\":[{\"id\":\"111\",\"changes\":[{\"field\":\"messages\",\"value\":{\"metadata\":{\"phone_number_id\":\"222\"},\"statuses\":[]}}]}]}",
            "ordinary-text" => Payload("ordinary synthetic text"),
            _ => "{\"object\":\"other\"}"
        };
        app.Fault.Commands.Clear();
        using var response = await Post(client, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("wrong-shape")]
    [InlineData("invalid-json")]
    [InlineData("depth")]
    [InlineData("budget")]
    public async Task MalformedAuthenticatedEnvelope_RejectsBeforeDatabaseCommands(string kind)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        var body = kind switch
        {
            "duplicate" => "{\"object\":\"other\",\"object\":\"whatsapp_business_account\",\"entry\":[]}",
            "wrong-shape" => "{\"object\":\"whatsapp_business_account\",\"entry\":{}}",
            "depth" => "{\"nested\":" + new string('[', 20) + "0" + new string(']', 20) + "}",
            "budget" => "{\"object\":\"whatsapp_business_account\",\"entry\":[" + string.Join(',', Enumerable.Repeat("{\"id\":\"111\",\"changes\":[]}", 257)) + "]}",
            _ => "not-json"
        };
        app.Fault.Commands.Clear();
        using var response = await Post(client, body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OversizedKnownAndStreamingBodies_AreBoundedWithoutPersistence(bool streaming)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        using var request = new HttpRequestMessage(HttpMethod.Post, Path);
        var bytes = Encoding.UTF8.GetBytes(new string(' ', 65537));
        request.Content = streaming ? new UnknownLengthContent(bytes) : new ByteArrayContent(bytes);
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + new string('0', 64));
        app.Fault.Commands.Clear();
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Fact]
    public async Task HandshakeRejectsDuplicateQueryAndExemptionDoesNotReachSiblingWrites()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        using var duplicate = await client.GetAsync(Path + "?hub.mode=subscribe&hub.verify_token=synthetic-subscription-token&hub.verify_token=wrong&hub.challenge=123");
        Assert.Equal(HttpStatusCode.Forbidden, duplicate.StatusCode);
        using var login = await client.PostAsync("/api/account/login", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        using var consent = await client.PostAsync("/api/student/me/waitlist-whatsapp", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, consent.StatusCode);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var noCsrf = await student.PostAsync("/api/student/me/waitlist-whatsapp", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        var controller = typeof(Static_X.API.Controllers.MetaWhatsAppWebhookController);
        Assert.Empty(controller.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute), true));
        Assert.Single(controller.GetMethod("Post")!.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.IgnoreAntiforgeryTokenAttribute), true));
    }

    [Theory]
    [InlineData("Recipients:0:GymId", "0")]
    [InlineData("Recipients:0:GymId", "-1")]
    [InlineData("Recipients:0:GymId", "invalid")]
    [InlineData("Recipients:0:WabaId", "")]
    [InlineData("Recipients:0:PhoneNumberId", "not-an-id")]
    [InlineData("VerifyToken", "")]
    [InlineData("Enabled", "invalid")]
    public async Task InvalidRecipientOrTokenConfiguration_DisablesEntireIngress(string key, string value)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var enabled = Enabled(app);
        await using var factory = enabled.WithWebHostBuilder(builder => builder.UseSetting("MetaWhatsApp:" + key, value));
        using var client = Client(factory);
        app.Fault.Commands.Clear();
        using var response = await Post(client, Payload(new string('A', 64)));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Fact]
    public async Task DuplicateRecipientPairWithConflictingGyms_DisablesAllRecipients()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var enabled = Enabled(app);
        await using var factory = enabled.WithWebHostBuilder(builder => builder
            .UseSetting("MetaWhatsApp:Recipients:1:WabaId", "111")
            .UseSetting("MetaWhatsApp:Recipients:1:PhoneNumberId", "222")
            .UseSetting("MetaWhatsApp:Recipients:1:GymId", "2"));
        using var client = Client(factory);
        app.Fault.Commands.Clear();
        using var response = await Post(client, Payload(new string('A', 64)));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(256, 200)]
    [InlineData(257, 403)]
    public async Task Handshake_ChallengeLengthBoundaryIsEnforced(int length, int status)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        var challenge = new string('1', length);
        using var response = await client.GetAsync(Path + "?hub.mode=subscribe&hub.verify_token=synthetic-subscription-token&hub.challenge=" + challenge);
        Assert.Equal(status, (int)response.StatusCode);
        if (status == 200) Assert.Equal(challenge, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ExactMaximumSignedBodyAndUtf8IrrelevantText_AreAcceptedWithoutPersistence()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await using var factory = Enabled(app);
        using var client = Client(factory);
        var body = Payload("irrelevant").Replace("irrelevant", "información sintética", StringComparison.Ordinal);
        body += new string(' ', 65536 - Encoding.UTF8.GetByteCount(body));
        Assert.Equal(65536, Encoding.UTF8.GetByteCount(body));
        app.Fault.Commands.Clear();
        using var response = await Post(client, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(app.Fault.Commands);
    }

    [Fact]
    public async Task HostingRequestLogs_DoNotExposeSubscriptionQueryOrInboundPayload()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var logs = new CapturingLogs();
        await using var enabled = Enabled(app);
        await using var factory = enabled.WithWebHostBuilder(builder => builder
            .UseSetting("Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics", "Information")
            .ConfigureLogging(logging => logging.AddProvider(logs)));
        using var client = Client(factory);
        using var handshake = await client.GetAsync(Path + "?hub.mode=subscribe&hub.verify_token=synthetic-subscription-token&hub.challenge=123");
        Assert.Equal(HttpStatusCode.OK, handshake.StatusCode);
        using var post = await Post(client, Payload("synthetic-private-message"));
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        var output = string.Join('\n', logs.Messages);
        Assert.DoesNotContain("synthetic-subscription-token", output);
        Assert.DoesNotContain("hub.verify_token", output);
        Assert.DoesNotContain("synthetic-private-message", output);
        Assert.DoesNotContain("9990000000001", output);
        Assert.DoesNotContain(Secret, output);
    }

    private sealed class CapturingLogs : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(Messages);
        public void Dispose() { }
    }

    private sealed class CaptureLogger : ILogger
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> messages;
        public CaptureLogger(System.Collections.Concurrent.ConcurrentQueue<string> messages) { this.messages = messages; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception));
    }

    private sealed class VerificationFault { public int Attempts { get; set; } }
    private sealed class RetryVerifier : IWaitlistWhatsAppVerifier
    {
        private readonly IWaitlistWhatsAppVerifier inner;
        private readonly VerificationFault fault;
        public RetryVerifier(IWaitlistWhatsAppVerifier inner, VerificationFault fault) { this.inner = inner; this.fault = fault; }
        public Task<bool> VerifyAsync(int trustedRecipientGymId, WaitlistWhatsAppInboundProof proof, CancellationToken cancellationToken)
        {
            if (++fault.Attempts == 1) throw new InvalidOperationException("synthetic internal failure");
            return inner.VerifyAsync(trustedRecipientGymId, proof, cancellationToken);
        }
    }

    private sealed class UnknownLengthContent : HttpContent
    {
        private readonly byte[] bytes;
        public UnknownLengthContent(byte[] bytes) { this.bytes = bytes; }
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();
    }
}
