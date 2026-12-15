using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    public async Task ScheduledReminderSimulation_UsesSavedLocalTimeAndSharesManualDeduplication(int catchUpMinutes)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var day = new DateOnly(2026, 12, 6);
        await SeedCoverageAsync(app, 1, day);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
        var scheduled = new DateTimeOffset(2026, 12, 6, 12, 30, 0, TimeSpan.Zero);
        app.Clock.Now = scheduled;
        Assert.True(await payments.RunScheduledReminderSimulationsAsync(1, default));
        Assert.Empty(await db.Set<FeeReminderSimulation>().ToArrayAsync());

        var settings = new FeeReminderScheduleSettings { BeforeEnabled = false, BeforeTime = "09:00", DueEnabled = true,
            DueTime = "09:30", OverdueEnabled = false, OverdueTime = "09:00" };
        using var saved = await SendAsync(admin, HttpMethod.Put, "/api/payments/reminders/schedule", settings);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        app.Clock.Now = scheduled.AddTicks(-1);
        Assert.True(await payments.RunScheduledReminderSimulationsAsync(1, default));
        Assert.Empty(await db.Set<FeeReminderSimulation>().ToArrayAsync());

        app.Clock.Now = scheduled.AddMinutes(catchUpMinutes);
        Assert.True(await payments.RunScheduledReminderSimulationsAsync(1, default));
        using (var retryScope = app.Factory.Services.CreateScope())
            Assert.True(await retryScope.ServiceProvider.GetRequiredService<IPaymentService>().RunScheduledReminderSimulationsAsync(1, default));
        using var manual = await app.PostAsync(admin, "/api/payments/reminders/simulations", new { phase = "due", businessDate = day });
        manual.EnsureSuccessStatusCode();
        Assert.Equal(0, await manual.Content.ReadFromJsonAsync<int>());
        var history = (await admin.GetFromJsonAsync<ReminderSimulationHistoryResponse>("/api/payments/reminders/simulations"))!;
        var recorded = Assert.Single(history.Items);
        Assert.Equal((day, "due", "09:30", "noConsent"), (recorded.BusinessDate, recorded.Phase, recorded.ScheduledTime, recorded.DeliveryStatus));
    }

    [Fact]
    public async Task ReminderSchedule_DisablesStagesAndPreservesTheRecordedLocalTime()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        await SeedCoverageAsync(app, 1, new DateOnly(2026, 12, 6));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 3, 0, 0, TimeSpan.Zero);
        const string schedulePath = "/api/payments/reminders/schedule";
        const string previewPath = "/api/payments/reminders/preview?phase=due";
        const string runPath = "/api/payments/reminders/simulations";
        var settings = new FeeReminderScheduleSettings { BeforeEnabled = true, BeforeTime = "09:00", DueEnabled = true,
            DueTime = "14:25", OverdueEnabled = false, OverdueTime = "11:00" };
        using var denied = await SendAsync(trainer, HttpMethod.Put, schedulePath, settings);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var saved = await SendAsync(admin, HttpMethod.Put, schedulePath, settings);
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        Assert.Equal("14:25", (await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(previewPath))!.ScheduledTime);
        var run = new { phase = "due", businessDate = new DateOnly(2026, 12, 6) };
        using var simulated = await app.PostAsync(admin, runPath, run);
        simulated.EnsureSuccessStatusCode();
        Assert.Equal(1, await simulated.Content.ReadFromJsonAsync<int>());
        using var disabled = await SendAsync(admin, HttpMethod.Put, schedulePath, new FeeReminderScheduleSettings
        {
            BeforeEnabled = true, BeforeTime = "09:00", DueEnabled = false, DueTime = "16:30", OverdueEnabled = false, OverdueTime = "11:00"
        });
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);
        var preview = (await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(previewPath))!;
        Assert.Null(preview.ScheduledTime);
        Assert.Empty(preview.Items);
        using var rejected = await app.PostAsync(admin, runPath, run);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var history = (await admin.GetFromJsonAsync<ReminderSimulationHistoryResponse>(runPath))!;
        Assert.Equal("14:25", Assert.Single(history.Items).ScheduledTime);
    }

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
        Assert.Equal("unverifiedWhatsApp", await PreviewStatus());
        await db.Set<FeeReminderConsent>().ExecuteUpdateAsync(set => set.SetProperty(row => row.ProtectedRecipient, "TEST-PROTECTED-RECIPIENT"));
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
        const string simulations = "/api/payments/reminders/simulations";
        var run = new { phase = "overdue", businessDate = new DateOnly(2026, 12, 13) };
        using var firstRun = await app.PostAsync(admin, simulations, run);
        firstRun.EnsureSuccessStatusCode();
        Assert.Equal(1, await firstRun.Content.ReadFromJsonAsync<int>());
        using var replay = await app.PostAsync(admin, simulations, run);
        replay.EnsureSuccessStatusCode();
        Assert.Equal(0, await replay.Content.ReadFromJsonAsync<int>());
        using var deniedHistory = await trainer.GetAsync(simulations);
        Assert.Equal(HttpStatusCode.Forbidden, deniedHistory.StatusCode);
        var history = (await admin.GetFromJsonAsync<ReminderSimulationHistoryResponse>(simulations))!;
        Assert.Equal(1, history.TotalCount);
        var saved = Assert.Single(history.Items);
        Assert.Equal("renewed", saved.DeliveryStatus);
        Assert.Equal(due, saved.DueOn);
        Assert.Equal(run.businessDate, saved.BusinessDate);
        app.Clock.Now = new DateTimeOffset(2027, 1, 5, 3, 0, 0, TimeSpan.Zero);
        using var staleRun = await app.PostAsync(admin, simulations, run);
        Assert.Equal(HttpStatusCode.Conflict, staleRun.StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=due"))!.Items);
        await db.Alumnos.Where(row => row.Id == 1).ExecuteUpdateAsync(set => set.SetProperty(row => row.IsActive, false));
        Assert.Empty((await admin.GetFromJsonAsync<PaymentReminderPreviewResponse>(path + "?phase=due"))!.Items);
    }
}
