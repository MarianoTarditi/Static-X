using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentPaymentAdjustmentsHttpTests
{
    [Fact]
    public async Task FirstCashPayment_BindsAdjustmentsAndKeepsReceiptAfterSettingsChange()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string settings = "/api/gym/settings/student-payments";
        const string payments = "/api/payments/students/1";
        using var denied = await trainer.GetAsync(settings);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var stale = await app.ConfirmationAsync(trainer);

        async Task SetAsync(long fee, int discount)
        {
            var csrf = await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Put, settings)
            { Content = JsonContent.Create(new { enrollmentFeeCents = fee, cashDiscountBasisPoints = discount }) };
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
            using var response = await admin.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await SetAsync(20000, 1000);
        using var rejected = await app.PostAsync(trainer, payments, stale);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var preview = await app.PostAsync(trainer, payments + "/preview", new { paidOn = "2026-11-15", method = 1 });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        AssertBreakdown(await preview.Content.ReadFromJsonAsync<JsonElement>(), 20000, 10009, 110090);
        using var paid = await app.PostAsync(trainer, payments, await app.ConfirmationAsync(trainer));
        Assert.Equal(HttpStatusCode.Created, paid.StatusCode);
        var id = (await paid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        await SetAsync(30000, 2000);
        AssertBreakdown(await trainer.GetFromJsonAsync<JsonElement>($"/api/payments/{id}/receipt"), 20000, 10009, 110090);

        using var transfer = await app.PostAsync(trainer, payments + "/preview", new { paidOn = "2026-11-15", method = 2 });
        Assert.Equal(HttpStatusCode.OK, transfer.StatusCode);
        AssertBreakdown(await transfer.Content.ReadFromJsonAsync<JsonElement>(), 0, 0, 100099);
        using var voided = await app.PostAsync(admin, $"{payments}/{id}/void", new { reason = "Correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        using var replacement = await app.PostAsync(trainer, payments + "/preview", new { paidOn = "2026-11-15", method = 2 });
        Assert.Equal(HttpStatusCode.OK, replacement.StatusCode);
        AssertBreakdown(await replacement.Content.ReadFromJsonAsync<JsonElement>(), 30000, 0, 130099);
    }

    private static void AssertBreakdown(JsonElement json, long enrollment, long discount, long total)
    {
        Assert.Equal(100099L, json.GetProperty("baseAmountCents").GetInt64());
        Assert.Equal(enrollment, json.GetProperty("enrollmentFeeCents").GetInt64());
        Assert.Equal(discount, json.GetProperty("cashDiscountCents").GetInt64());
        Assert.Equal(total, json.GetProperty("amountCents").GetInt64());
    }
}
