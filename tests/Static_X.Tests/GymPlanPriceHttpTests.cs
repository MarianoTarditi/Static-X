using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Payments;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class GymPlanPriceHttpTests
{
    [Fact]
    public async Task PrepaidRenewal_UsesPriceAtNewPeriodStart_AndRejectsStalePreview()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        const string payments = "/api/payments/students/1";
        using var first = await app.PostAsync(admin, payments, await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var original = (await first.Content.ReadFromJsonAsync<PaymentResponse>())!;

        using var created = await app.PostAsync(admin, "/api/gym/settings/plans", new { name = "Open gym" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plan = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        var prices = $"/api/gym/settings/plans/{plan}/prices";
        var csrf = await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var assign = new HttpRequestMessage(HttpMethod.Put, $"/api/students/1/plan/{plan}");
        assign.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var assigned = await admin.SendAsync(assign);
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        var today = new DateOnly(2026, 11, 15);
        var renewal = today.AddDays(30);

        using var missingPrice = await app.PostAsync(admin, payments + "/preview", new { paidOn = today, method = 1 });
        Assert.Equal(HttpStatusCode.Conflict, missingPrice.StatusCode);
        using var initial = await app.PostAsync(admin, prices, new { amountCents = 200000, effectiveFrom = today });
        Assert.Equal(HttpStatusCode.NoContent, initial.StatusCode);
        var stale = await app.ConfirmationAsync(admin);
        using var scheduled = await app.PostAsync(admin, prices, new { amountCents = 300000, effectiveFrom = renewal });
        Assert.Equal(HttpStatusCode.NoContent, scheduled.StatusCode);
        using var duplicate = await app.PostAsync(admin, prices, new { amountCents = 400000, effectiveFrom = renewal });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var rejected = await app.PostAsync(admin, payments, stale);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);

        using var confirmed = await app.PostAsync(admin, payments, await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        var payment = (await confirmed.Content.ReadFromJsonAsync<PaymentResponse>())!;
        Assert.Equal(300000L, payment.AmountCents);
        Assert.Equal(renewal, payment.ExtensionStart);
        Assert.NotEqual(original.PriceId, payment.PriceId);
        Assert.Equal(100099L, original.AmountCents);
        var planPrices = await admin.GetFromJsonAsync<PassPriceResponse[]>(prices);
        Assert.Equal(payment.PriceId, Assert.Single(planPrices!, price => price.EffectiveFrom == renewal).Id);
        var general = Assert.Single((await admin.GetFromJsonAsync<PassPriceResponse[]>("/api/payments/prices"))!);
        Assert.Equal(original.PriceId, general.Id);
    }
}
