using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionQrHttpTests
{
    [Fact]
    public async Task ReceptionRules_RecordWarningsButRejectAdminExceptions()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var update = new HttpRequestMessage(HttpMethod.Put, "/api/reception/settings/grace-period")
            { Content = JsonContent.Create(new { graceDays = 0, warningDays = 3 }) };
        update.Headers.Add("X-CSRF-TOKEN", token);
        using var saved = await admin.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        app.Clock.Now = new DateTimeOffset(2026, 12, 12, 3, 0, 0, TimeSpan.Zero);
        using var manual = await app.PostAsync(trainer, Manual, null);
        await ReceiptAsync(manual, true, "CoverageExpiringSoon", "Trainer");
        using var qr = await app.PostAsync(trainer, Scan, new { pass = await IssueAsync(app, student) });
        await ReceiptAsync(qr, true, "CoverageExpiringSoon", "Trainer");

        app.Clock.Now = app.Clock.Now.AddDays(3);
        const string exceptionPath = "/api/reception/students/1/exceptions";
        using var denied = await app.PostAsync(trainer, exceptionPath, null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var disabled = await app.PostAsync(admin, exceptionPath, null);
        Assert.Equal(HttpStatusCode.Conflict, disabled.StatusCode);
        var summary = await admin.GetFromJsonAsync<JsonElement>("/api/reception/summary");
        Assert.Equal(0, summary.GetProperty("totalAttempts").GetInt32());
    }

    [Fact]
    public async Task ExpiredCoverage_DeniesManualAndQrDespiteLegacyGraceSetting()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);

        const string settingsPath = "/api/reception/settings/grace-period";
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var update = new HttpRequestMessage(HttpMethod.Put, settingsPath) { Content = JsonContent.Create(new { graceDays = 1 }) };
        update.Headers.Add("X-CSRF-TOKEN", token);
        using var saved = await admin.SendAsync(update);
        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Gimnasios.Where(gym => gym.Id == 1).ExecuteUpdateAsync(row => row.SetProperty(gym => gym.ReceptionGraceDays, 1));
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(settingsPath)).GetProperty("graceDays").GetInt32());

        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 2, 59, 50, TimeSpan.Zero);
        var pass = await IssueAsync(app, student);
        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        using var manual = await app.PostAsync(trainer, Manual, null);
        await ReceiptAsync(manual, false, "CoverageExpired", "Trainer");
        using var qr = await app.PostAsync(trainer, Scan, new { pass });
        await ReceiptAsync(qr, false, "CoverageExpired", "Trainer");
        using var freshPass = await app.PostAsync(student, Issue, null);
        Assert.Equal(HttpStatusCode.Forbidden, freshPass.StatusCode);
    }

    private const string Issue = "/api/student/me/reception/pass";
    private const string Scan = "/api/reception/qr/attempts";
    private const string Manual = "/api/reception/students/1/attempts";
    private const string Invalid = "El pase de ingreso no es válido, venció o ya fue utilizado.";

    [Fact]
    public async Task Issue_RequiresLiveSelectedStudentCsrfAndCoverage_AndReturnsOpaqueThirtySecondPass()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = Client(app.Factory);
        using var denied = await app.PostAsync(student, Issue, null);
        await ProblemAsync(denied, HttpStatusCode.Forbidden, "Se requiere una ficha activa con cobertura de pagos vigente.");
        using var noSession = await anonymous.PostAsync(Issue, null);
        await EmptyAsync(noSession, HttpStatusCode.Unauthorized);
        foreach (var actor in new[] { admin, platform })
        {
            using var wrongRole = await app.PostAsync(actor, Issue, null);
            await EmptyAsync(wrongRole, HttpStatusCode.Forbidden);
        }
        using var noCsrf = await student.PostAsync(Issue, null);
        Status(noCsrf, HttpStatusCode.BadRequest);
        await PayAsync(app, admin);
        var first = await IssueAsync(app, student);
        var second = await IssueAsync(app, student);
        Assert.NotEqual(first, second);
        Assert.Equal(0, await CountAsync(admin));
    }

    [Fact]
    public async Task Scan_RejectsTamperingForeignGymUnauthorizedCsrfExpiryAndReplay_AndPreservesManualAttempts()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = Client(app.Factory);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        using var foreign = await app.LoginAsync(AccountRole.Trainer);
        using var unselected = await app.PostAsync(foreign, Scan, new { pass = "bad" });
        await EmptyAsync(unselected, HttpStatusCode.Forbidden);
        using var selected = await app.PostAsync(foreign, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        await PayAsync(app, admin);
        var pass = await IssueAsync(app, student);
        using var noSession = await anonymous.PostAsJsonAsync(Scan, new { pass });
        await EmptyAsync(noSession, HttpStatusCode.Unauthorized);
        foreach (var actor in new[] { student, platform })
        {
            using var wrongRole = await app.PostAsync(actor, Scan, new { pass });
            await EmptyAsync(wrongRole, HttpStatusCode.Forbidden);
        }
        using var noCsrf = await trainer.PostAsJsonAsync(Scan, new { pass });
        Status(noCsrf, HttpStatusCode.BadRequest);
        foreach (var (actor, value) in new[] { (trainer, "bad"), (trainer, (pass[0] == 'A' ? "B" : "A") + pass[1..]), (foreign, pass) })
        {
            using var invalid = await app.PostAsync(actor, Scan, new { pass = value });
            await ProblemAsync(invalid, HttpStatusCode.BadRequest, Invalid);
        }
        Assert.Equal(0, await CountAsync(admin));
        app.Clock.Now = app.Clock.Now.AddSeconds(30).AddTicks(-1);
        using var admitted = await app.PostAsync(trainer, Scan, new { pass, gymId = 2, studentId = 2 });
        await ReceiptAsync(admitted, true, "PaidCoverage", "Trainer");
        using var replay = await app.PostAsync(admin, Scan, new { pass });
        await ProblemAsync(replay, HttpStatusCode.BadRequest, Invalid);
        Assert.Equal(1, await CountAsync(admin));
        var expiring = await IssueAsync(app, student);
        app.Clock.Now = app.Clock.Now.AddSeconds(30);
        using var expired = await app.PostAsync(trainer, Scan, new { pass = expiring });
        await ProblemAsync(expired, HttpStatusCode.BadRequest, Invalid);
        Assert.Equal(1, await CountAsync(admin));
        using var secondScan = await app.PostAsync(admin, Scan, new { pass = await IssueAsync(app, student) });
        await ReceiptAsync(secondScan, true, "PaidCoverage", "GymAdmin");
        using var manual = await app.PostAsync(trainer, Manual, null);
        await ReceiptAsync(manual, true, "PaidCoverage", "Trainer");
        Assert.Equal(3, await CountAsync(admin));
    }

    [Fact]
    public async Task Scan_RechecksCoverageAndStudentMembershipFromTheCurrentSnapshot()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        var payment = await PayAsync(app, admin);
        var pass = await IssueAsync(app, student);
        var stale = await IssueAsync(app, student);
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{payment}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        using var denied = await app.PostAsync(admin, Scan, new { pass });
        await ReceiptAsync(denied, false, "NoPayment", "GymAdmin");
        using var replay = await app.PostAsync(admin, Scan, new { pass });
        await ProblemAsync(replay, HttpStatusCode.BadRequest, Invalid);
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var deactivate = new HttpRequestMessage(HttpMethod.Patch, "/api/students/1/deactivate");
        deactivate.Headers.Add("X-CSRF-TOKEN", token);
        using var deactivated = await admin.SendAsync(deactivate);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        using var invalid = await app.PostAsync(admin, Scan, new { pass = stale });
        await ProblemAsync(invalid, HttpStatusCode.BadRequest, Invalid);
        Assert.Equal(1, await CountAsync(admin));
    }

    [Fact]
    public async Task Scan_RejectsPassThatExpiresAtTheTenantLockBoundary()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var pass = await IssueAsync(app, student);
        var gate = new LockClock(() => app.Clock.Now = app.Clock.Now.AddSeconds(30));
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var scanner = await LoginAsync(app, factory, AccountRole.Trainer);
        using var expired = await app.PostAsync(scanner, Scan, new { pass });
        await ProblemAsync(expired, HttpStatusCode.BadRequest, Invalid);
        Assert.True(gate.Advanced);
        Assert.Equal(0, await CountAsync(admin));
    }

    [Fact]
    public async Task Scan_OverlappingRequestsConsumeOnce_AndFailedAppendDoesNotConsume()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var pass = await IssueAsync(app, student);
        var gate = new TransactionGate();
        using var factory = app.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<StaticXDbContext>(options => options.AddInterceptors(gate))));
        using var scanner = await LoginAsync(app, factory, AccountRole.Trainer);
        gate.Armed = true;
        // SQLite uses one fixture connection. Pause the first HTTP request before it opens its transaction.
        var first = app.PostAsync(scanner, Scan, new { pass });
        try
        {
            var reached = await Task.WhenAny(gate.Entered.Task, first).WaitAsync(TimeSpan.FromSeconds(10));
            if (reached == first)
            {
                using var premature = await first;
                Assert.Equal(HttpStatusCode.OK, premature.StatusCode);
                Assert.Fail("The first scan did not reach the reception transaction.");
            }
            using var second = await app.PostAsync(admin, Scan, new { pass });
            await ReceiptAsync(second, true, "PaidCoverage", "GymAdmin");
        }
        finally { gate.Release.TrySetResult(); }
        using var replay = await first;
        await ProblemAsync(replay, HttpStatusCode.BadRequest, Invalid);
        Assert.Equal(1, await CountAsync(admin));

        var retry = await IssueAsync(app, student);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TRIGGER RejectQr BEFORE INSERT ON ReceptionAttempts
            BEGIN SELECT RAISE(ABORT, 'Injected persistence detail'); END;
            """);
        using var failure = await app.PostAsync(admin, Scan, new { pass = retry });
        await ProblemAsync(failure, HttpStatusCode.InternalServerError, "Se produjo un error inesperado.");
        Assert.Equal(1, await CountAsync(admin));
        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER RejectQr");
        using var recovered = await app.PostAsync(admin, Scan, new { pass = retry });
        await ReceiptAsync(recovered, true, "PaidCoverage", "GymAdmin");
        Assert.Equal(2, await CountAsync(admin));
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpClient> LoginAsync(PaymentHttpApp app, WebApplicationFactory<Program> factory, AccountRole role)
    {
        var client = Client(factory);
        using var login = await app.PostAsync(client, "/api/account/login", new { email = role + "@example.invalid", password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<long> PayAsync(PaymentHttpApp app, HttpClient admin)
    {
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        return (await payment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
    }

    private static async Task<string> IssueAsync(PaymentHttpApp app, HttpClient student)
    {
        using var response = await app.PostAsync(student, Issue + "?gymId=2&studentId=2", null);
        Status(response, HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "expiresAt", "pass" }, json.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(app.Clock.Now.AddSeconds(30), json.GetProperty("expiresAt").GetDateTimeOffset());
        var pass = json.GetProperty("pass").GetString();
        Assert.Matches("^[A-Za-z0-9_-]{32,2048}$", pass!);
        return pass!;
    }

    private static async Task<int> CountAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement>("/api/reception/attempts")).GetProperty("totalCount").GetInt32();

    private static async Task ReceiptAsync(HttpResponseMessage response, bool admitted, string reason, string actor)
    {
        Status(response, HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(admitted, body.GetProperty("admitted").GetBoolean());
        Assert.Equal(reason, body.GetProperty("reason").GetString());
        Assert.Equal(actor, body.GetProperty("actorId").GetString());
        Assert.Equal(1, body.GetProperty("studentId").GetInt32());
        Assert.Equal(1, body.GetProperty("gymId").GetInt32());
        Assert.False(body.TryGetProperty("pass", out _));
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Status(response, status);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
        Assert.Equal(title, body.GetProperty("title").GetString());
        Assert.False(body.TryGetProperty("detail", out _));
    }

    private static async Task EmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Status(response, status);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    private static void Status(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private sealed class LockClock : DbCommandInterceptor
    {
        private readonly Action advance;
        public bool Advanced { get; private set; }
        public LockClock(Action advance) { this.advance = advance; }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (!Advanced && command.CommandText.StartsWith("UPDATE \"Gimnasios\"", StringComparison.Ordinal))
            {
                Advanced = true;
                advance();
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class TransactionGate : DbTransactionInterceptor
    {
        public bool Armed { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection,
            TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            if (Armed && Entered.TrySetResult()) await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }
}
