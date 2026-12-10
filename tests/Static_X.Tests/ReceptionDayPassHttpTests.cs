using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionDayPassHttpTests
{
    [Fact]
    public async Task DayPass_DisablesSalesAndAdmissionButPreservesHistoricalReceiptAndCash()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 2, 59, 0, TimeSpan.Zero);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Gimnasios.Where(gym => gym.Id == 1).ExecuteUpdateAsync(row => row.SetProperty(gym => gym.ReceptionDayPassPriceCents, 1200L));
        var pass = new ReceptionDayPass
        {
            GymId = 1, StudentId = 1, ActorId = "Trainer", BusinessDate = new DateOnly(2026, 11, 15),
            AmountCents = 1200L, Method = PaymentMethod.Cash, CreatedAt = app.Clock.Now, RequestId = Guid.NewGuid()
        };
        db.Add(pass);
        await db.SaveChangesAsync();

        const string settings = "/api/reception/settings/day-pass";
        var csrf = await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var update = new HttpRequestMessage(HttpMethod.Put, settings) { Content = JsonContent.Create(new { amountCents = 1200 }) };
        update.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var configured = await admin.SendAsync(update);
        Assert.Equal(HttpStatusCode.Conflict, configured.StatusCode);
        Assert.Equal(0L, (await trainer.GetFromJsonAsync<JsonElement>(settings)).GetProperty("amountCents").GetInt64());
        using var sale = await app.PostAsync(trainer, "/api/reception/students/1/day-passes", new { requestId = Guid.NewGuid(), expectedAmountCents = 1200, method = 1 });
        Assert.Equal(HttpStatusCode.Conflict, sale.StatusCode);

        using var entry = await app.PostAsync(trainer, "/api/reception/students/1/attempts", null);
        Assert.Equal(HttpStatusCode.OK, entry.StatusCode);
        var decision = await entry.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(decision.GetProperty("admitted").GetBoolean());
        Assert.Equal("NoPayment", decision.GetProperty("reason").GetString());
        Assert.Equal(1200L, (await trainer.GetFromJsonAsync<JsonElement>($"/api/reception/day-passes/{pass.Id}/receipt")).GetProperty("amountCents").GetInt64());
        Assert.Equal(1200L, (await admin.GetFromJsonAsync<JsonElement>("/api/payments/cash/preview")).GetProperty("expectedCashCents").GetInt64());
        Assert.Equal(1, await db.Set<ReceptionDayPass>().CountAsync());
    }
}
