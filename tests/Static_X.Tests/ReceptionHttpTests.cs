using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.Services.Interfaces;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionHttpTests
{
    private const string Attempt = "/api/reception/students/1/attempts";

    [Fact]
    public async Task Attempt_UsesSelectedStaffAndReevaluatesAfterPayment()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/students/roster")).StatusCode);
        // Assignment is informational: the trainer sees the ficha before and after it.
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/students/1/profile")).StatusCode);
        var assignmentToken = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var assignmentRequest = new HttpRequestMessage(HttpMethod.Put, "/api/students/1/trainer")
        {
            Content = JsonContent.Create(new { trainerAccountId = "Trainer" })
        };
        assignmentRequest.Headers.Add("X-CSRF-TOKEN", assignmentToken);
        using var assigned = await admin.SendAsync(assignmentRequest);
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/students/1/profile")).StatusCode);

        using var denied = await app.PostAsync(trainer, Attempt + "?gymId=2&actorId=forged&role=GymAdmin",
            new { gymId = 2, studentId = 2, actorId = "forged", admitted = true });
        var deniedId = await AssertReceiptAsync(denied, false, "NoPayment", "Trainer", app.Clock.GetUtcNow());
        var confirmation = await app.ConfirmationAsync(admin);
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", confirmation);
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);

        using var admitted = await app.PostAsync(admin, Attempt, null);
        var admittedId = await AssertReceiptAsync(admitted, true, "PaidCoverage", "GymAdmin", app.Clock.GetUtcNow());
        Assert.True(admittedId > deniedId);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var audit = await db.ReceptionAttempts.OrderBy(a => a.Id).ToArrayAsync();
        Assert.Collection(audit,
            attempt => AssertAudit(attempt, deniedId, ReceptionReason.NoPayment, "Trainer", app.Clock.Now),
            attempt => AssertAudit(attempt, admittedId, ReceptionReason.PaidCoverage, "GymAdmin", app.Clock.Now));
    }

    [Fact]
    public async Task Attempt_RequiresSelectedStaffAndCsrf_AndHidesMissingAndForeignFicha()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var unauthenticated = await anonymous.PostAsync(Attempt, null);
        using var forbiddenStudent = await app.PostAsync(student, Attempt, null);
        using var forbiddenPlatform = await app.PostAsync(platform, Attempt, null);
        using var missingCsrf = await trainer.PostAsync(Attempt, null);
        using var invalid = await app.PostAsync(trainer, "/api/reception/students/0/attempts", null);
        AssertStatus(unauthenticated, HttpStatusCode.Unauthorized);
        AssertStatus(forbiddenStudent, HttpStatusCode.Forbidden);
        AssertStatus(forbiddenPlatform, HttpStatusCode.Forbidden);
        AssertStatus(missingCsrf, HttpStatusCode.BadRequest);
        AssertStatus(invalid, HttpStatusCode.BadRequest);
        foreach (var response in new[] { unauthenticated, forbiddenStudent, forbiddenPlatform })
            Assert.Empty(await response.Content.ReadAsStringAsync());
        Assert.Equal("Se requiere un identificador de alumno positivo.", (await invalid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        using var foreign = await app.PostAsync(trainer, "/api/reception/students/2/attempts", null);
        using var missing = await app.PostAsync(trainer, "/api/reception/students/999/attempts", null);
        foreach (var response in new[] { foreign, missing })
        {
            AssertStatus(response, HttpStatusCode.NotFound);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("No se encontró al alumno.", problem.GetProperty("title").GetString());
            Assert.Equal(404, problem.GetProperty("status").GetInt32());
            Assert.False(problem.TryGetProperty("detail", out _));
        }

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await db.ReceptionAttempts.ToArrayAsync());
        Assert.Empty(await db.Payments.ToArrayAsync());
        Assert.Equal(new long[] { 0, 0 }, await db.Alumnos.OrderBy(s => s.Id).Select(s => s.PaymentRevision).ToArrayAsync());
        db.GymMemberships.Add(new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
        using var unselected = await app.LoginAsync(AccountRole.Trainer);
        using var forbiddenUnselected = await app.PostAsync(unselected, Attempt, null);
        AssertStatus(forbiddenUnselected, HttpStatusCode.Forbidden);
        Assert.Empty(await forbiddenUnselected.Content.ReadAsStringAsync());
        Assert.Empty(await db.ReceptionAttempts.ToArrayAsync());
        using var first = await app.PostAsync(trainer, Attempt, null);
        Assert.Equal(1, await AssertReceiptAsync(first, false, "NoPayment", "Trainer", app.Clock.Now));
    }

    [Fact]
    public async Task Attempt_UsesTheBuenosAiresBoundaryAndIgnoresStudentAppAdmission()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        var confirmation = await app.ConfirmationAsync(admin);
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", confirmation);
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        var paymentId = (await payment.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.GymMemberships.Where(m => m.AccountId == "Student").ExecuteUpdateAsync(m => m.SetProperty(x => x.IsAccepted, false).SetProperty(x => x.IsEnabled, false));

        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 2, 59, 59, TimeSpan.Zero);
        using var before = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(before, false, "CoverageNotStarted", "Trainer", app.Clock.Now, new DateOnly(2026, 11, 14));
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        using var firstDay = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(firstDay, true, "PaidCoverage", "Trainer", app.Clock.Now);

        await db.Alumnos.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.AccountId, (string?)null));
        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 2, 59, 59, TimeSpan.Zero);
        using var lastDay = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(lastDay, true, "PaidCoverage", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 14));
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        using var expired = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(expired, false, "CoverageExpired", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 15));

        var renewal = await app.ConfirmationAsync(admin);
        using var paidAgain = await app.PostAsync(admin, "/api/payments/students/1", renewal);
        Assert.Equal(HttpStatusCode.Created, paidAgain.StatusCode);
        var renewalId = (await paidAgain.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        using var renewed = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(renewed, true, "PaidCoverage", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 15));
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var deactivateRequest = new HttpRequestMessage(HttpMethod.Patch, "/api/students/1/deactivate");
        deactivateRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var deactivate = await admin.SendAsync(deactivateRequest);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        using var inactive = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(inactive, false, "InactiveStudent", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 15));
        await db.Alumnos.Where(s => s.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, true));

        using var voidRenewal = await app.PostAsync(admin, $"/api/payments/students/1/{renewalId}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voidRenewal.StatusCode);
        using var afterVoid = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(afterVoid, false, "CoverageExpired", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 15));
        using var voidFirst = await app.PostAsync(admin, $"/api/payments/students/1/{paymentId}/void", new { reason = "Test correction" });
        Assert.Equal(HttpStatusCode.NoContent, voidFirst.StatusCode);
        using var allVoided = await app.PostAsync(staff, Attempt, null);
        await AssertReceiptAsync(allVoided, false, "NoPayment", "Trainer", app.Clock.Now, new DateOnly(2026, 12, 15));
        Assert.Equal(8, await db.ReceptionAttempts.CountAsync());
    }

    [Fact]
    public async Task Boundary_RejectsUntrustedOrStaleAuthority_AndAuditCannotBeRewritten()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IReceptionService>();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var revision = await db.GymMemberships.Where(m => m.AccountId == "Trainer").Select(m => m.Revision).SingleAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(0, AccountRole.Trainer, "Trainer", revision, 1, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(1, AccountRole.SuperAdmin, "Trainer", revision, 1, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(1, AccountRole.Trainer, " ", revision, 1, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(1, AccountRole.Trainer, "Trainer", Guid.NewGuid(), 1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RecordAsync(1, AccountRole.Trainer, "Trainer", revision, 0, default));
        Assert.Empty(await db.ReceptionAttempts.ToArrayAsync());

        var receipt = await service.RecordAsync(1, AccountRole.Trainer, "Trainer", revision, 1, default);
        Assert.NotNull(receipt);
        var attempt = await db.ReceptionAttempts.SingleAsync();
        var entry = db.Entry(attempt);
        entry.Property(x => x.Reason).CurrentValue = ReceptionReason.PaidCoverage;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ReceptionAttempts.Remove(attempt);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        var stored = await db.ReceptionAttempts.AsNoTracking().SingleAsync();
        AssertAudit(stored, receipt.Id, ReceptionReason.NoPayment, "Trainer", app.Clock.Now);
    }

    [Fact]
    public async Task Attempt_WhenAppendFails_ReturnsSafeErrorWithoutRecordingAnAttempt()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var staff = await app.LoginAsync(AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TEMP TRIGGER RejectReception BEFORE INSERT ON ReceptionAttempts
            BEGIN SELECT RAISE(ABORT, 'Injected persistence detail'); END;
            """);

        using var response = await app.PostAsync(staff, Attempt, null);
        AssertStatus(response, HttpStatusCode.InternalServerError);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Se produjo un error inesperado.", problem.GetProperty("title").GetString());
        Assert.Equal(500, problem.GetProperty("status").GetInt32());
        Assert.DoesNotContain("Injected persistence detail", problem.GetRawText());
        Assert.Empty(await db.ReceptionAttempts.ToArrayAsync());
        Assert.Empty(await db.Payments.ToArrayAsync());
        Assert.Equal(0, await db.Alumnos.Where(s => s.Id == 1).Select(s => s.PaymentRevision).SingleAsync());
    }

    private static async Task<long> AssertReceiptAsync(HttpResponseMessage response, bool admitted, string reason, string actor, DateTimeOffset now,
        DateOnly? businessDate = null)
    {
        AssertStatus(response, HttpStatusCode.OK);
        var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(admitted, receipt.GetProperty("admitted").GetBoolean());
        Assert.Equal(reason, receipt.GetProperty("reason").GetString());
        Assert.Equal(actor, receipt.GetProperty("actorId").GetString());
        Assert.Equal(1, receipt.GetProperty("gymId").GetInt32());
        Assert.Equal(1, receipt.GetProperty("studentId").GetInt32());
        Assert.True(now.EqualsExact(receipt.GetProperty("occurredAt").GetDateTimeOffset()));
        Assert.Equal(businessDate ?? new DateOnly(2026, 11, 15), DateOnly.ParseExact(receipt.GetProperty("businessDate").GetString()!, "yyyy-MM-dd"));
        var id = receipt.GetProperty("id").GetInt64();
        Assert.True(id > 0);
        return id;
    }

    private static void AssertStatus(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private static void AssertAudit(ReceptionAttempt attempt, long id, ReceptionReason reason, string actor, DateTimeOffset now)
    {
        Assert.Equal(id, attempt.Id);
        Assert.Equal(reason, attempt.Reason);
        Assert.Equal(actor, attempt.ActorId);
        Assert.Equal(1, attempt.GymId);
        Assert.Equal(1, attempt.StudentId);
        Assert.True(now.EqualsExact(attempt.OccurredAt));
        Assert.Equal(new DateOnly(2026, 11, 15), attempt.BusinessDate);
    }
}
