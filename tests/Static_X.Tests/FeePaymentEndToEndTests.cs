using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Xunit;

namespace Static_X.Tests;

/// <summary>Walks use case CU-01 (register a student fee payment) end to end through the HTTP API only.</summary>
public sealed class FeePaymentEndToEndTests
{
    private const string Attempt = "/api/reception/students/1/attempts";
    private const string StudentPayments = "/api/payments/students/1";

    [Fact]
    public async Task CU01_PreviewRegisterReceiptOwnHistoryAdmitVoidAndDenyAgain()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        // Business day 2026-11-15 in Buenos Aires, fixed through the injected TimeProvider.
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);

        // 1. Without coverage, reception denies the manual admission.
        await AssertAttemptAsync(await app.PostAsync(trainer, Attempt, null), admitted: false, "NoPayment");

        // 2. Staff previews the payment: trusted price and a 30-day period starting on the paid-on date.
        using var preview = await app.PostAsync(trainer, StudentPayments + "/preview", new { paidOn = "2026-11-15", method = PaymentMethod.Cash });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var terms = await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(100099, terms.GetProperty("amountCents").GetInt64());
        Assert.Equal("2026-11-15", terms.GetProperty("extensionStart").GetString());
        Assert.Equal("2026-12-15", terms.GetProperty("coverageEndExclusive").GetString());

        // 3. Staff confirms with the protected preview token and an idempotency key.
        using var registered = await app.PostAsync(trainer, StudentPayments, new
        {
            paidOn = "2026-11-15",
            method = PaymentMethod.Cash,
            previewToken = terms.GetProperty("previewToken").GetString(),
            idempotencyKey = Guid.NewGuid().ToString("N")
        });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var paymentId = (await registered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();

        // 4. The staff receipt shows the period paid by this payment.
        var staffReceipt = await ReadAsync(admin, $"/api/payments/{paymentId}/receipt");
        Assert.Equal(100099, staffReceipt.GetProperty("amountCents").GetInt64());
        Assert.Equal("2026-11-15", staffReceipt.GetProperty("extensionStart").GetString());
        Assert.Equal("2026-12-15", staffReceipt.GetProperty("coverageEndExclusive").GetString());
        Assert.False(staffReceipt.GetProperty("isVoid").GetBoolean());

        // 5. The student sees the payment in My Payments and opens the same receipt.
        var ownPayments = await ReadAsync(student, "/api/student/me/payments");
        Assert.Equal(paymentId, Assert.Single(ownPayments.EnumerateArray()).GetProperty("id").GetInt64());
        var ownReceipt = await ReadAsync(student, $"/api/student/me/payments/{paymentId}/receipt");
        Assert.Equal("2026-11-15", ownReceipt.GetProperty("extensionStart").GetString());

        // 6. Reception now admits the student on paid coverage.
        await AssertAttemptAsync(await app.PostAsync(trainer, Attempt, null), admitted: true, "PaidCoverage");

        // 7. A Trainer cannot void; the GymAdmin voids with a reason.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await app.PostAsync(trainer, $"{StudentPayments}/{paymentId}/void", new { reason = "Error de carga" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await app.PostAsync(admin, $"{StudentPayments}/{paymentId}/void", new { reason = "Error de carga" })).StatusCode);
        Assert.True((await ReadAsync(admin, $"/api/payments/{paymentId}/receipt")).GetProperty("isVoid").GetBoolean());

        // 8. Without a valid payment, reception denies again.
        await AssertAttemptAsync(await app.PostAsync(trainer, Attempt, null), admitted: false, "NoPayment");
    }

    /// <summary>Reads a successful no-store JSON response.</summary>
    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Asserts the reception decision and reason returned for a manual admission attempt.</summary>
    private static async Task AssertAttemptAsync(HttpResponseMessage response, bool admitted, string reason)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var decision = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(admitted, decision.GetProperty("admitted").GetBoolean());
            Assert.Equal(reason, decision.GetProperty("reason").GetString());
        }
    }
}
