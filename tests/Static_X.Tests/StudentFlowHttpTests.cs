using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

/// <summary>Shared HTTP fixtures for student payment, reception and notification scenarios.</summary>
public sealed partial class StudentFlowHttpTests
{
    private static async Task SeedCoverageAsync(PaymentHttpApp app, int studentId, DateOnly? end = null)
    {
        using var scope = Scope(app, out var db);
        var price = await db.GymPassPrices.SingleAsync(p => p.GymId == 1);
        var start = new DateOnly(2026, 11, 15);
        db.Payments.Add(new Payment
        {
            GymId = 1, StudentId = studentId, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents,
            PaidOn = start, Method = PaymentMethod.Cash, ExtensionStart = start, CoverageStart = start,
            CoverageEndExclusive = end ?? new DateOnly(2026, 12, 6), ActorId = "GymAdmin",
            CreatedAt = app.Clock.Now, IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
        });
        await db.SaveChangesAsync();
    }

    private static IServiceScope Scope(PaymentHttpApp app, out StaticXDbContext db)
    {
        var scope = app.Factory.Services.CreateScope();
        db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        return scope;
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null,
        Guid? revision = null, bool csrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        if (csrf) request.Headers.Add("X-CSRF-TOKEN", (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString());
        return await client.SendAsync(request);
    }

}
