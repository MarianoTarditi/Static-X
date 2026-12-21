using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BLL.DTOs.Payments;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class AuditHttpTests
{
    private const string Year = "from=2026-01-01&to=2026-12-31";

    [Fact]
    public async Task Payments_RegisterAndVoid_AreAuditedAndRebuildTheStudentTrace()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var first = await RegisterAsync(app, admin);
        var second = await RegisterAsync(app, admin);
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{second.Id}/void", new { reason = "Cobro duplicado" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);

        var report = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/payments?{Year}");
        // The initial tariff, two payments and the void, newest first.
        Assert.Equal(4, report.GetProperty("totalCount").GetInt32());
        var items = report.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(new[] { 2, 1, 1, 3 }, items.Select(i => i.GetProperty("event").GetInt32()));
        var voidRow = items[0];
        Assert.Equal("Cobro duplicado", voidRow.GetProperty("detail").GetString());
        Assert.Equal(second.Id, voidRow.GetProperty("paymentId").GetInt64());
        Assert.Equal("Ana Own", voidRow.GetProperty("studentName").GetString());
        Assert.Equal(items[1].GetProperty("paidUntilAfter").GetString(), voidRow.GetProperty("paidUntilBefore").GetString());
        Assert.Equal(items[2].GetProperty("paidUntilAfter").GetString(), voidRow.GetProperty("paidUntilAfter").GetString());
        Assert.Contains(voidRow.GetProperty("changes").EnumerateArray(), c => c.GetProperty("field").GetString() == "voidReason");
        Assert.Contains(items[2].GetProperty("changes").EnumerateArray(), c => c.GetProperty("field").GetString() == "amountCents" &&
            c.GetProperty("before").ValueKind == JsonValueKind.Null);

        var filtered = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/payments?{Year}&event=1&student=ana");
        Assert.Equal(2, filtered.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/audit/payments?from=2026-12-31&to=2026-01-01")).StatusCode);

        var trace = await admin.GetFromJsonAsync<JsonElement>("/api/audit/students/1/trace");
        Assert.False(trace.GetProperty("originalBeforeAudit").GetBoolean());
        Assert.Equal(JsonValueKind.Null, trace.GetProperty("originalPaidUntil").ValueKind);
        var steps = trace.GetProperty("transformations").EnumerateArray().ToArray();
        Assert.Equal(new[] { 1, 1, 2 }, steps.Select(s => s.GetProperty("event").GetInt32()));
        Assert.Equal(first.CoverageEndExclusive.ToString("yyyy-MM-dd"), trace.GetProperty("currentPaidUntil").GetString());
        Assert.Equal(steps[^1].GetProperty("paidUntilAfter").GetString(), trace.GetProperty("currentPaidUntil").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/audit/students/2/trace")).StatusCode);
    }

    [Fact]
    public async Task Audit_IsNeverGrantedToTrainersByDefault()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync("/api/audit/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync("/api/audit/events")).StatusCode);
        var trainerPermissions = await trainer.GetFromJsonAsync<JsonElement>("/api/account/permissions");
        Assert.DoesNotContain(trainerPermissions.EnumerateArray(), p => p.GetProperty("module").GetInt32() == 6);
        var adminPermissions = await admin.GetFromJsonAsync<JsonElement>("/api/account/permissions");
        Assert.Contains(adminPermissions.EnumerateArray(), p => p.GetProperty("module").GetInt32() == 6 && p.GetProperty("action").GetInt32() == 1);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/audit/payments")).StatusCode);

        // An administrator grants it explicitly; the server enforces it on the trainer's next request.
        using var assigned = await SendAsync(admin, HttpMethod.Put, "/api/gym-users/Trainer/permissions",
            new { groupIds = Array.Empty<int>(), permissions = new[] { new { module = 6, action = 1 } } });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/audit/events")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync("/api/payments/prices")).StatusCode);
    }

    [Fact]
    public async Task FailedSignIns_AreAuditedWithTheirReason_ButAnsweredIdentically()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = app.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var unknown = await app.PostAsync(anonymous, "/api/account/login", new { gymId = 1, email = "nobody@example.invalid", password = "CorrectPassword1!" });
        using var wrong = await app.PostAsync(anonymous, "/api/account/login", new { gymId = 1, email = "GymAdmin@example.invalid", password = "WrongPassword1!" });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(unknown.StatusCode, wrong.StatusCode);
        Assert.Equal((await unknown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString(),
            (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var gymEvents = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/events?event=2");
        // The gym only sees its own people; an email that matches nobody belongs to no gym.
        var failure = Assert.Single(gymEvents.GetProperty("items").EnumerateArray());
        Assert.Equal(3, failure.GetProperty("failureReason").GetInt32());
        Assert.Equal("GymAdmin@example.invalid", failure.GetProperty("email").GetString());

        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        var platformEvents = await platform.GetFromJsonAsync<JsonElement>($"/api/platform/audit/events?event=2");
        Assert.Contains(platformEvents.GetProperty("items").EnumerateArray(), e => e.GetProperty("failureReason").GetInt32() == 1 &&
            e.GetProperty("email").GetString() == "nobody@example.invalid" && e.GetProperty("accountId").ValueKind == JsonValueKind.Null);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/platform/audit/events")).StatusCode);
    }

    [Fact]
    public async Task SessionsReport_ShowsHowEachSessionEnded()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var other = await app.LoginAsync(AccountRole.GymAdmin);
        using (other)
            Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(other, "/api/account/logout", null)).StatusCode);

        var sessions = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/sessions?user=gymadmin");
        var states = sessions.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("status").GetString()).OrderBy(s => s).ToArray();
        Assert.Equal(new[] { "Active", "Logout" }, states);
        var events = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/events");
        var kinds = events.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("event").GetInt32()).ToArray();
        Assert.Equal(2, kinds.Count(k => k == 1));
        Assert.Single(kinds, 3);
        // Another gym's people never appear: the trainer of this gym did not sign in.
        var trainer = await admin.GetFromJsonAsync<JsonElement>($"/api/audit/sessions?user=trainer");
        Assert.Equal(0, trainer.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public void EveryCollectionAndSessionWrite_LeavesAnAuditRecordInTheSameMethod()
    {
        var folder = Path.Combine(RepositoryRoot(), "src", "Static_X.DAL", "Repositories", "Implementations");
        var collection = new Regex(@"context\.(Payments|GymPassPrices|Set<CashClosing>\(\))(?![A-Za-z])[^;]*?\.(Add|AddRange|Update|Remove|ExecuteUpdateAsync|ExecuteDeleteAsync)\(", RegexOptions.Singleline);
        var session = new Regex(@"(Set<AccountSession>\(\)[^;]*?\.(ExecuteUpdateAsync|ExecuteDeleteAsync)\(|context\.Add\(session\)|ActiveSessions\([^;]*?\.ExecuteUpdateAsync\(|active\.[^;]*?\.ExecuteUpdateAsync\()", RegexOptions.Singleline);
        var checkedMethods = 0;
        foreach (var file in Directory.GetFiles(folder, "*.cs"))
            foreach (var method in File.ReadAllText(file).Split("/// <summary>"))
            {
                if (collection.IsMatch(method))
                {
                    checkedMethods++;
                    Assert.True(method.Contains("PaymentAuditEntries.Add(", StringComparison.Ordinal), $"{Path.GetFileName(file)} writes collections without audit:\n{method[..Math.Min(200, method.Length)]}");
                }
                if (session.IsMatch(method))
                {
                    checkedMethods++;
                    Assert.True(method.Contains("AddSessionAudit(", StringComparison.Ordinal), $"{Path.GetFileName(file)} writes sessions without audit:\n{method[..Math.Min(200, method.Length)]}");
                }
            }
        Assert.True(checkedMethods >= 7, $"Only {checkedMethods} write paths were found; the scan no longer matches the code.");
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, object body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(method, route) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Static-X.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static async Task<PaymentResponse> RegisterAsync(PaymentHttpApp app, HttpClient admin)
    {
        using var response = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>())!;
    }
}
