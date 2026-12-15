using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Payments;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string ReminderActivityPath = "/api/payments/reminders/activity";

    [Fact]
    public async Task ReminderActivity_FiltersAndPagesOnlySelectedGymWithoutProofFields()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = Scope(app, out var db);
        var day = new DateOnly(2026, 12, 6);
        FeeReminderAttempt Attempt(int gym, string phase, DateOnly date, FeeReminderAttemptState state) => new()
        {
            PaymentId = 123, VerificationBinding = "fixture-verification-binding", State = state,
            Simulation = new FeeReminderSimulation { GymId = gym, StudentId = gym, StudentName = gym == 1 ? "Ana" : "Foreign",
                Phase = phase, BusinessDate = date, DueOn = date, DeliveryStatus = "eligible" }
        };
        db.AddRange(Attempt(1, "before", day, FeeReminderAttemptState.CoverageChanged),
            Attempt(1, "due", day.AddDays(1), FeeReminderAttemptState.VerificationChanged),
            Attempt(1, "due", day, FeeReminderAttemptState.Simulated),
            Attempt(1, "overdue", day, FeeReminderAttemptState.Uncertain),
            Attempt(1, "before", day.AddDays(2), FeeReminderAttemptState.Pending),
            Attempt(2, "before", day.AddDays(3), FeeReminderAttemptState.Expired));
        await db.SaveChangesAsync();

        using var response = await admin.GetAsync(ReminderActivityPath + "?status=omitted&pageSize=1&gymId=2");
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, payload.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(payload.GetProperty("items").EnumerateArray());
        Assert.Equal(new[] { "businessDate", "deliveryEvidence", "omissionReason", "phase", "status", "studentId", "studentName" },
            item.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal("2026-12-07", item.GetProperty("businessDate").GetString());
        Assert.Equal("omitted", item.GetProperty("status").GetString());
        Assert.Equal("verificationChanged", item.GetProperty("omissionReason").GetString());

        var second = (await admin.GetFromJsonAsync<ReminderActivityResponse>(ReminderActivityPath + "?status=omitted&pageSize=1&page=2"))!;
        Assert.Equal(2, second.Page);
        Assert.Equal("coverageChanged", Assert.Single(second.Items).OmissionReason);
        foreach (var status in new[] { "simulated", "pending", "uncertain" })
        {
            var filtered = (await admin.GetFromJsonAsync<ReminderActivityResponse>($"{ReminderActivityPath}?status={status}"))!;
            Assert.Equal(1, filtered.TotalCount);
            var matching = Assert.Single(filtered.Items);
            Assert.Equal(status, matching.Status);
            Assert.Null(matching.OmissionReason);
        }
    }

    [Fact]
    public async Task ReminderActivity_RejectsInvalidQueriesAndNonAdministratorSessions()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = Client(app.Factory);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var unauthenticated = await anonymous.GetAsync(ReminderActivityPath);
        using var deniedTrainer = await trainer.GetAsync(ReminderActivityPath);
        using var deniedPlatform = await platform.GetAsync(ReminderActivityPath + "?gymId=1");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedTrainer.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedPlatform.StatusCode);

        foreach (var query in new[] { "status=delivered", "page=0", "pageSize=101", "page=2147483647&pageSize=100" })
        {
            using var invalid = await admin.GetAsync($"{ReminderActivityPath}?{query}");
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        var empty = (await admin.GetFromJsonAsync<ReminderActivityResponse>(ReminderActivityPath))!;
        Assert.Equal(0, empty.TotalCount);
        Assert.Empty(empty.Items);
    }
}
