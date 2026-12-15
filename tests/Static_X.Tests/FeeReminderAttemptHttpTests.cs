using System.Net.Http.Json;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Static_X.API.Integrations;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    private const string ReminderConsentPath = "/api/student/me/fee-reminder-consent";
    private const string ReminderHistoryPath = "/api/payments/reminders/simulations";
    private const string SyntheticReminderPhone = "+12025550101";

    [Fact]
    public async Task ReminderAttempt_RecordsOneLocalSimulationAcrossManualAndScheduledRunsWithoutContactData()
    {
        var simulator = new ReminderSimulatorProbe();
        await using var app = await PaymentHttpApp.CreateAsync(simulator);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        var id = await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var consent = await db.Set<FeeReminderConsent>().AsNoTracking().SingleAsync();
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

        Assert.True(await payments.RunScheduledReminderSimulationsAsync(1, default));
        await payments.ProcessReminderAttemptsAsync(1, default);
        await payments.ProcessReminderAttemptsAsync(1, default);

        Assert.Equal(id, Assert.Single(simulator.Ids));
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.Simulated, attempt.State);
        Assert.Equal(app.Clock.Now, attempt.StartedAt);
        Assert.Equal(app.Clock.Now, attempt.CompletedAt);
        Assert.NotEqual(consent.SenderDigest, attempt.VerificationBinding);
        Assert.NotEqual(consent.ProtectedRecipient, attempt.VerificationBinding);
        var history = await admin.GetStringAsync(ReminderHistoryPath);
        Assert.Contains("\"deliveryStatus\":\"eligible\"", history, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticReminderPhone[1..], history, StringComparison.Ordinal);
        Assert.DoesNotContain(consent.ProtectedRecipient!, history, StringComparison.Ordinal);
        Assert.DoesNotContain(consent.SenderDigest!, history, StringComparison.Ordinal);
        Assert.DoesNotContain(attempt.VerificationBinding, history, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("renewal", FeeReminderAttemptState.CoverageChanged)]
    [InlineData("revocation", FeeReminderAttemptState.VerificationChanged)]
    [InlineData("replacement", FeeReminderAttemptState.VerificationChanged)]
    [InlineData("unreadable", FeeReminderAttemptState.RecipientUnavailable)]
    [InlineData("nextDay", FeeReminderAttemptState.Expired)]
    public async Task ReminderAttempt_RevalidatesLiveFactsAndSkipsWithoutStarting(string change, FeeReminderAttemptState expected)
    {
        var simulator = new ReminderSimulatorProbe();
        await using var app = await PaymentHttpApp.CreateAsync(simulator);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student, unreadable: change == "unreadable");
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
        switch (change)
        {
            case "renewal":
                var original = await db.Payments.AsNoTracking().SingleAsync();
                db.Payments.Add(new Payment
                {
                    GymId = 1, StudentId = 1, Sequence = 2, PriceId = original.PriceId, AmountCents = original.AmountCents,
                    PaidOn = original.CoverageEndExclusive, Method = PaymentMethod.Cash, ExtensionStart = original.CoverageEndExclusive,
                    CoverageStart = original.CoverageStart, CoverageEndExclusive = original.CoverageEndExclusive.AddDays(30),
                    PreviousPaymentId = original.Id, ActorId = "GymAdmin", CreatedAt = app.Clock.Now,
                    IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
                });
                await db.SaveChangesAsync();
                break;
            case "revocation":
                using (var revoked = await SendAsync(student, HttpMethod.Delete, ReminderConsentPath)) revoked.EnsureSuccessStatusCode();
                break;
            case "replacement":
                await VerifyReminderPhoneAsync(app, student, "+12025550102");
                break;
            case "nextDay":
                app.Clock.Now = app.Clock.Now.AddHours(14);
                break;
        }

        await payments.ProcessReminderAttemptsAsync(1, default);
        Assert.Empty(simulator.Ids);
        var attempt = await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(expected, attempt.State);
        Assert.Null(attempt.StartedAt);
        Assert.Equal(app.Clock.Now, attempt.CompletedAt);
    }

    [Fact]
    public async Task ReminderAttempt_UsesTheCurrentScheduleBeforeStarting()
    {
        var simulator = new ReminderSimulatorProbe();
        await using var app = await PaymentHttpApp.CreateAsync(simulator);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await QueueReminderAttemptAsync(app, admin, student);
        using var scope = Scope(app, out var db);
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
        var schedule = db.Set<FeeReminderSchedule>().Where(row => row.GymId == 1);
        await schedule.ExecuteUpdateAsync(write => write.SetProperty(row => row.DueTime, new TimeOnly(13, 0)));
        await payments.ProcessReminderAttemptsAsync(1, default);
        Assert.Equal(FeeReminderAttemptState.Pending, await db.Set<FeeReminderAttempt>().Select(row => row.State).SingleAsync());

        await schedule.ExecuteUpdateAsync(write => write.SetProperty(row => row.DueEnabled, false));
        await payments.ProcessReminderAttemptsAsync(1, default);
        Assert.Empty(simulator.Ids);
        Assert.Equal(FeeReminderAttemptState.ScheduleChanged, await db.Set<FeeReminderAttempt>().Select(row => row.State).SingleAsync());
    }

    [Fact]
    public async Task ReminderAttempt_InterruptedStartIsDurableAndOnlyItsGymCanCompleteIt()
    {
        var simulator = new ReminderSimulatorProbe { Interrupt = true };
        await using var app = await PaymentHttpApp.CreateAsync(simulator);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        var id = await QueueReminderAttemptAsync(app, admin, student);
        using (var scope = Scope(app, out var db))
        {
            db.Add(new FeeReminderSchedule { GymId = 2 });
            await db.SaveChangesAsync();
            var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();
            await payments.ProcessReminderAttemptsAsync(2, default);
            Assert.Empty(simulator.Ids);
            Assert.Equal(FeeReminderAttemptState.Pending, (await db.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync()).State);
            await Assert.ThrowsAsync<InvalidOperationException>(() => payments.ProcessReminderAttemptsAsync(1, default));
        }

        using var fresh = Scope(app, out var store);
        await fresh.ServiceProvider.GetRequiredService<IPaymentService>().ProcessReminderAttemptsAsync(1, default);
        Assert.Equal(id, Assert.Single(simulator.Ids));
        var repository = fresh.ServiceProvider.GetRequiredService<IPaymentRepository>();
        Assert.False(await repository.CompleteReminderAttemptAsync(2, id, app.Clock.Now, default));
        var attempt = await store.Set<FeeReminderAttempt>().AsNoTracking().SingleAsync();
        Assert.Equal(FeeReminderAttemptState.Uncertain, attempt.State);
        Assert.Equal(app.Clock.Now, attempt.StartedAt);
        Assert.Null(attempt.CompletedAt);
    }

    private static async Task<long> QueueReminderAttemptAsync(PaymentHttpApp app, HttpClient admin, HttpClient student, bool unreadable = false)
    {
        var day = new DateOnly(2026, 12, 6);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
        await SeedCoverageAsync(app, 1, day);
        using var granted = await SendAsync(student, HttpMethod.Put, ReminderConsentPath);
        granted.EnsureSuccessStatusCode();
        await VerifyReminderPhoneAsync(app, student, SyntheticReminderPhone);
        using var scope = Scope(app, out var db);
        if (unreadable)
            await db.Set<FeeReminderConsent>().ExecuteUpdateAsync(write => write.SetProperty(row => row.ProtectedRecipient, "fixture-invalid"));
        var settings = new FeeReminderScheduleSettings { BeforeEnabled = false, BeforeTime = "09:00", DueEnabled = true,
            DueTime = "09:30", OverdueEnabled = false, OverdueTime = "09:00" };
        using var saved = await SendAsync(admin, HttpMethod.Put, "/api/payments/reminders/schedule", settings);
        saved.EnsureSuccessStatusCode();
        using var result = await app.PostAsync(admin, ReminderHistoryPath, new { phase = "due", businessDate = day });
        result.EnsureSuccessStatusCode();
        Assert.Equal(1, await result.Content.ReadFromJsonAsync<int>());
        return await db.Set<FeeReminderAttempt>().Select(row => row.SimulationId).SingleAsync();
    }

    private static async Task VerifyReminderPhoneAsync(PaymentHttpApp app, HttpClient student, string phone)
    {
        using var requested = await app.PostAsync(student, ReminderConsentPath + "/verification", new { phone });
        requested.EnsureSuccessStatusCode();
        var challenge = (await requested.Content.ReadFromJsonAsync<FeeReminderChallengeResponse>())!;
        using var scope = app.Factory.Services.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<IPaymentService>().VerifyFeeReminderAsync(1, phone,
            challenge.Message[FeeReminderChallengeResponse.Prefix.Length..], default));
    }

    private sealed class ReminderSimulatorProbe : IFeeReminderDeliverySimulator
    {
        public bool Interrupt { get; init; }
        public List<long> Ids { get; } = [];

        public Task SimulateAsync(long simulationId, CancellationToken cancellationToken)
        {
            Ids.Add(simulationId);
            return Interrupt ? Task.FromException(new InvalidOperationException("Interrupted simulation.")) :
                new LocalFeeReminderDeliverySimulator().SimulateAsync(simulationId, cancellationToken);
        }
    }
}
