using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Payments;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task ReminderPreview_ReportsConsentAndVerificationWithoutExposingProof()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
        await SeedCoverageAsync(app, 1, new DateOnly(2026, 12, 6));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        const string previewPath = "/api/payments/reminders/preview?phase=due";
        const string consentPath = "/api/student/me/fee-reminder-consent";
        async Task<string> PreviewStatus() => Assert.Single((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(previewPath))!.Items).DeliveryStatus;

        Assert.Equal("noConsent", await PreviewStatus());
        using var grant = await SendAsync(student, HttpMethod.Put, consentPath);
        grant.EnsureSuccessStatusCode();
        Assert.Equal("unverifiedWhatsApp", await PreviewStatus());

        using var scope = Scope(app, out var db);
        const string senderDigest = "TEST-SENDER-DIGEST";
        await db.Set<FeeReminderConsent>().ExecuteUpdateAsync(set => set
            .SetProperty(row => row.VerifiedAt, app.Clock.Now).SetProperty(row => row.SenderDigest, senderDigest));
        Assert.Equal("eligible", await PreviewStatus());
        Assert.DoesNotContain(senderDigest, await admin.GetStringAsync(previewPath), StringComparison.Ordinal);

        using var revoke = await SendAsync(student, HttpMethod.Delete, consentPath);
        revoke.EnsureSuccessStatusCode();
        Assert.Equal("noConsent", await PreviewStatus());
    }

    [Fact]
    public async Task ReminderPreview_UsesLocalMilestonesAndExcludesRenewedAndInactiveStudents()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var due = new DateOnly(2026, 12, 6);
        await SeedCoverageAsync(app, 1, due);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string path = "/api/payments/reminders/preview";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var invalid = await admin.GetAsync(path + "?phase=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 0, TimeSpan.Zero);
        using var result = await admin.GetAsync(path + "?phase=before&gymId=2");
        result.EnsureSuccessStatusCode();
        Assert.True(result.Headers.CacheControl?.NoStore);
        var before = (await result.Content.ReadFromJsonAsync<PaymentReminderPreviewResponse>())!;
        Assert.Equal(new DateOnly(2026, 12, 3), before.BusinessDate);
        Assert.Equal(due, Assert.Single(before.Items).DueOn);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
        Assert.Single((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=due"))!.Items);
        app.Clock.Now = app.Clock.Now.AddDays(7);
        Assert.Single((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=overdue"))!.Items);
        app.Clock.Now = app.Clock.Now.AddDays(1);
        Assert.Empty((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=overdue"))!.Items);
        app.Clock.Now = app.Clock.Now.AddDays(-1);
        using var scope = Scope(app, out var db);
        var original = await db.Payments.SingleAsync();
        db.Payments.Add(new Payment
        {
            GymId = 1, StudentId = 1, Sequence = 2, PriceId = original.PriceId, AmountCents = original.AmountCents,
            PaidOn = due, Method = PaymentMethod.Cash, ExtensionStart = due, CoverageStart = original.CoverageStart,
            CoverageEndExclusive = due.AddDays(30), PreviousPaymentId = original.Id, ActorId = "GymAdmin",
            CreatedAt = app.Clock.Now, IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
        });
        await db.SaveChangesAsync();
        Assert.Empty((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=overdue"))!.Items);
        app.Clock.Now = new DateTimeOffset(2027, 1, 5, 3, 0, 0, TimeSpan.Zero);
        Assert.Single((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=due"))!.Items);
        await db.Alumnos.Where(row => row.Id == 1).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsActive, false));
        Assert.Empty((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=due"))!.Items);
    }
}
