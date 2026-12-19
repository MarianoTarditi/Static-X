using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Accounts;
using BLL.DTOs.Payments;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class CashPreviewHttpTests
{
    [Fact]
    public async Task ClosingHistory_PagesOriginalSnapshotsForTheSelectedGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string path = "/api/payments/cash/closings";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        var payment = await RegisterAsync(app, admin, PaymentMethod.Cash);
        var firstDate = new DateOnly(2026, 11, 16);
        using var closed = await app.PostAsync(admin, "/api/payments/cash/close", new CashClosingRequest
        {
            RequestKey = Guid.NewGuid(), BusinessDate = firstDate, ExpectedCashCents = 100099, CountedCashCents = 100099
        });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{payment.Id}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);

        app.Clock.Now = app.Clock.Now.AddDays(1);
        using var second = await app.PostAsync(admin, "/api/payments/cash/close", new CashClosingRequest
        {
            RequestKey = Guid.NewGuid(), BusinessDate = firstDate.AddDays(1), ExpectedCashCents = 0, CountedCashCents = 0
        });
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        using var invalid = await admin.GetAsync(path + "?pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var newest = await admin.GetAsync(path + "?pageSize=1&gymId=2");
        Assert.Equal(HttpStatusCode.OK, newest.StatusCode);
        Assert.True(newest.Headers.CacheControl?.NoStore);
        var newestPage = (await newest.Content.ReadFromJsonAsync<CashClosingPageResponse>())!;
        Assert.Equal(2, newestPage.TotalCount);
        Assert.Equal(firstDate.AddDays(1), Assert.Single(newestPage.Items).BusinessDate);
        var olderPage = (await admin.GetFromJsonAsync<CashClosingPageResponse>(path + "?page=2&pageSize=1"))!;
        Assert.Equal(2, olderPage.TotalCount);
        var older = Assert.Single(olderPage.Items);
        Assert.Equal(firstDate, older.BusinessDate);
        Assert.Equal(100099L, older.TotalCollectedCents);
        Assert.Equal((1, 0), (Assert.Single(older.Methods, row => row.Method == PaymentMethod.Cash).ValidCount,
            Assert.Single(older.Methods, row => row.Method == PaymentMethod.Cash).VoidCount));
        var beyond = (await admin.GetFromJsonAsync<CashClosingPageResponse>(path + "?page=3&pageSize=1"))!;
        Assert.Empty(beyond.Items);
        Assert.Equal(2, beyond.TotalCount);
        var notice = Assert.Single((await admin.GetFromJsonAsync<NotificationPageResponse>("/api/notifications"))!.Items);
        Assert.Equal("paymentVoided", notice.Kind);
        Assert.Equal(100099L, notice.AmountCents);
    }

    [Fact]
    public async Task Closing_DiscrepancyNotifiesAdministratorsDespiteLegacyStoredOptOut()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Set<NotificationPreference>().Add(new NotificationPreference { GymId = 1, AccountId = "GymAdmin", CashClosingDiscrepancy = false });
            await db.SaveChangesAsync();
        }
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        using var saved = await app.PostAsync(admin, "/api/payments/cash/close", new CashClosingRequest
        {
            RequestKey = Guid.NewGuid(), BusinessDate = new DateOnly(2026, 11, 16), ExpectedCashCents = 0, CountedCashCents = 50,
            Explanation = "Test discrepancy"
        });
        saved.EnsureSuccessStatusCode();
        var notice = Assert.Single((await admin.GetFromJsonAsync<NotificationPageResponse>("/api/notifications"))!.Items);
        Assert.Equal(50, notice.DifferenceCents);
    }

    [Fact]
    public async Task Void_NotifiesAdministratorsDespiteLegacyStoredOptOut()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Set<NotificationPreference>().Add(new NotificationPreference { GymId = 1, AccountId = "GymAdmin", PaymentVoided = false, CashClosingDiscrepancy = false });
            await db.SaveChangesAsync();
        }
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        var payment = await RegisterAsync(app, admin, PaymentMethod.Cash);
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{payment.Id}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        var notice = Assert.Single((await admin.GetFromJsonAsync<NotificationPageResponse>("/api/notifications"))!.Items);
        Assert.Equal("paymentVoided", notice.Kind);
    }

    [Fact]
    public async Task NotificationInbox_ConfirmedDiscrepancyReplaysOnceAndReadActionsRequireCsrf()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string path = "/api/notifications";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        var input = new CashClosingRequest { RequestKey = Guid.NewGuid(), BusinessDate = new DateOnly(2026, 11, 16),
            ExpectedCashCents = 0, CountedCashCents = 99, Explanation = "Test discrepancy" };
        using var saved = await app.PostAsync(admin, "/api/payments/cash/close", input);
        saved.EnsureSuccessStatusCode();
        using var replay = await app.PostAsync(admin, "/api/payments/cash/close", input);
        replay.EnsureSuccessStatusCode();
        using var response = await admin.GetAsync(path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var page = (await response.Content.ReadFromJsonAsync<NotificationPageResponse>())!;
        Assert.Equal(1, page.UnreadCount);
        var notice = Assert.Single(page.Items);
        Assert.Equal(99, notice.DifferenceCents);
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        async Task<HttpStatusCode> MarkAsync(string route, bool includeToken = true)
        {
            using var message = new HttpRequestMessage(HttpMethod.Patch, route);
            if (includeToken) message.Headers.Add("X-CSRF-TOKEN", token);
            using var result = await admin.SendAsync(message);
            return result.StatusCode;
        }
        Assert.Equal(HttpStatusCode.BadRequest, await MarkAsync($"{path}/{notice.Id}/read", includeToken: false));
        Assert.Equal(HttpStatusCode.NotFound, await MarkAsync($"{path}/999999/read"));
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync($"{path}/{notice.Id}/read"));
        var read = Assert.Single((await admin.GetFromJsonAsync<NotificationPageResponse>(path))!.Items);
        Assert.Equal(app.Clock.Now, read.ReadAt);
        app.Clock.Now = app.Clock.Now.AddDays(1);
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync($"{path}/{notice.Id}/read"));
        input.RequestKey = Guid.NewGuid();
        input.BusinessDate = input.BusinessDate.AddDays(1);
        using var second = await app.PostAsync(admin, "/api/payments/cash/close", input);
        second.EnsureSuccessStatusCode();
        Assert.Single((await admin.GetFromJsonAsync<NotificationPageResponse>(path + "?unreadOnly=true"))!.Items);
        Assert.Equal(HttpStatusCode.NoContent, await MarkAsync(path + "/read-all"));
        var unread = (await admin.GetFromJsonAsync<NotificationPageResponse>(path + "?unreadOnly=true"))!;
        Assert.Equal(0, unread.UnreadCount);
        Assert.Empty(unread.Items);
        var all = (await admin.GetFromJsonAsync<NotificationPageResponse>(path))!;
        Assert.Equal(2, all.Items.Count);
        Assert.Equal(read.ReadAt, all.Items[1].ReadAt);

        app.Clock.Now = app.Clock.Now.AddDays(1);
        input.RequestKey = Guid.NewGuid();
        input.BusinessDate = input.BusinessDate.AddDays(1);
        using var third = await app.PostAsync(admin, "/api/payments/cash/close", input);
        third.EnsureSuccessStatusCode();
        Assert.Equal(3, (await admin.GetFromJsonAsync<NotificationPageResponse>(path))!.Items.Count);
    }

    [Fact]
    public async Task Closing_ChecksFreshCashAndReplaysTheSnapshotAfterLaterLedgerChanges()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 15, 0, 0, TimeSpan.Zero);
        var cash = await RegisterAsync(app, admin, PaymentMethod.Cash);
        const string path = "/api/payments/cash/close";
        var request = new CashClosingRequest
        {
            RequestKey = Guid.NewGuid(), BusinessDate = new DateOnly(2026, 11, 16),
            ExpectedCashCents = 100099, CountedCashCents = 100000
        };
        using var noExplanation = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.BadRequest, noExplanation.StatusCode);
        request.Explanation = "  Diferencia en el recuento.  ";
        using var denied = await app.PostAsync(trainer, path, request);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        request.ExpectedCashCents = 0;
        using var stale = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        request.ExpectedCashCents = 100099;
        using var closed = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.True(closed.Headers.CacheControl?.NoStore);
        var original = (await closed.Content.ReadFromJsonAsync<CashClosingResponse>())!;
        Assert.Equal("GymAdmin", original.ClosedBy);
        Assert.Equal(app.Clock.Now, original.ClosedAt);
        Assert.Equal(100099L, original.TotalCollectedCents);
        Assert.Equal(-99L, original.DifferenceCents);
        Assert.Equal("Diferencia en el recuento.", original.Explanation);

        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{cash.Id}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        await RegisterAsync(app, admin, PaymentMethod.Transfer);
        var key = request.RequestKey;
        request.RequestKey = Guid.NewGuid();
        using var duplicate = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        request.RequestKey = key;
        app.Clock.Now = app.Clock.Now.AddDays(1);
        using var replay = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await closed.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        request.CountedCashCents = 99000;
        using var changedReplay = await app.PostAsync(admin, path, request);
        Assert.Equal(HttpStatusCode.Conflict, changedReplay.StatusCode);
    }

    [Fact]
    public async Task Preview_UsesRegistrationDayAndSeparatesVoidsForTheSelectedAdministrator()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string path = "/api/payments/cash/preview";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var opening = new DateTimeOffset(2026, 11, 16, 3, 0, 0, TimeSpan.Zero);
        app.Clock.Now = opening.AddTicks(-1);
        await RegisterAsync(app, admin, PaymentMethod.Cash);
        app.Clock.Now = opening;
        using var empty = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        var emptyPreview = (await empty.Content.ReadFromJsonAsync<CashPreviewResponse>())!;
        Assert.Equal(0, emptyPreview.TotalCollectedCents);
        Assert.Equal(Enum.GetValues<PaymentMethod>(), emptyPreview.Methods.Select(row => row.Method));

        await RegisterAsync(app, admin, PaymentMethod.Cash);
        var transfer = await RegisterAsync(app, admin, PaymentMethod.Transfer);
        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{transfer.Id}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);

        using var response = await admin.GetAsync(path + "?gymId=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var preview = (await response.Content.ReadFromJsonAsync<CashPreviewResponse>())!;
        Assert.Equal(new DateOnly(2026, 11, 16), preview.BusinessDate);
        Assert.Equal(100099, preview.ExpectedCashCents);
        Assert.Equal(100099, preview.TotalCollectedCents);
        var cash = Assert.Single(preview.Methods, row => row.Method == PaymentMethod.Cash);
        Assert.Equal((1, 100099L, 0, 0L), (cash.ValidCount, cash.ValidCents, cash.VoidCount, cash.VoidCents));
        var transferTotals = Assert.Single(preview.Methods, row => row.Method == PaymentMethod.Transfer);
        Assert.Equal((0, 0L, 1, 100099L), (transferTotals.ValidCount, transferTotals.ValidCents, transferTotals.VoidCount, transferTotals.VoidCents));
    }

    private static async Task<PaymentResponse> RegisterAsync(PaymentHttpApp app, HttpClient admin, PaymentMethod method)
    {
        const string path = "/api/payments/students/1";
        var paidOn = new DateOnly(2026, 11, 15);
        using var preview = await app.PostAsync(admin, path + "/preview", new { paidOn, method });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var terms = (await preview.Content.ReadFromJsonAsync<PaymentPreviewResponse>())!;
        using var saved = await app.PostAsync(admin, path,
            new { paidOn, method, terms.PreviewToken, idempotencyKey = Guid.NewGuid().ToString("N") });
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        return (await saved.Content.ReadFromJsonAsync<PaymentResponse>())!;
    }
}
