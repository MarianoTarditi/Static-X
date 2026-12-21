using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentFlowHttpTests
{
    /// <summary>Posts a reception DNI attempt and returns its reason code, Spanish message and optional first name.</summary>
    private static async Task<(bool Admitted, string Reason, string Message, string? FirstName, string Raw)> EnterDniAsync(
        PaymentHttpApp app, HttpClient staff, string dni)
    {
        using var reply = await app.PostAsync(staff, "/api/reception/dni/attempts", new { dni });
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        Assert.True(reply.Headers.CacheControl?.NoStore);
        var raw = await reply.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(raw).RootElement;
        return (json.GetProperty("admitted").GetBoolean(), json.GetProperty("reason").GetString()!, json.GetProperty("message").GetString()!,
            json.GetProperty("firstName").GetString(), raw);
    }

    [Fact]
    public async Task ReceptionDni_OnlyAdmitsCurrentCoverageAndUsesTheLatestAssignment()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        var day = new DateOnly(2026, 12, 6);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
        await SeedCoverageAsync(app, 1, day.AddDays(10));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = Scope(app, out var db);
        const string editor = "/api/students/1/dni";
        Task<(bool Admitted, string Reason, string Message, string? FirstName, string Raw)> Enter(string dni) => EnterDniAsync(app, trainer, dni);

        Assert.False(await admin.GetFromJsonAsync<bool>(editor));
        var unknown = await Enter("12345678");
        Assert.Equal((false, "DniNotFound", "DNI no encontrado", (string?)null), (unknown.Admitted, unknown.Reason, unknown.Message, unknown.FirstName));
        Assert.Equal(0, await db.ReceptionAttempts.CountAsync());
        Assert.Equal("InvalidDni", (await Enter("12ab")).Reason);
        using var assigned = await SendAsync(admin, HttpMethod.Put, editor, new { dni = "12.345.678" });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        Assert.True(await admin.GetFromJsonAsync<bool>(editor));
        Assert.Matches("^[0-9A-F]{64}$", (await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).DniLookup!);
        var admitted = await Enter("12345678");
        Assert.True(admitted.Admitted);
        Assert.Equal(("PaidCoverage", "Ingreso registrado"), (admitted.Reason, admitted.Message));
        Assert.Equal((await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).FirstName, admitted.FirstName);
        Assert.DoesNotContain("12345678", admitted.Raw);
        Assert.DoesNotContain((await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).DniLookup!, admitted.Raw);
        Assert.Equal(1, await db.ReceptionAttempts.CountAsync(attempt => attempt.Reason == ReceptionReason.PaidCoverage));
        using var corrected = await SendAsync(admin, HttpMethod.Put, editor, new { dni = "23456789" });
        Assert.Equal(HttpStatusCode.NoContent, corrected.StatusCode);
        Assert.Equal("DniNotFound", (await Enter("12345678")).Reason);
        app.Clock.Now = app.Clock.Now.AddDays(10);
        var expired = await Enter("23456789");
        Assert.Equal((false, "CoverageExpired", "Cuota vencida", (string?)null), (expired.Admitted, expired.Reason, expired.Message, expired.FirstName));
        Assert.Equal(1, await db.ReceptionAttempts.CountAsync(attempt => attempt.Reason == ReceptionReason.PaidCoverage));
        using var cleared = await SendAsync(admin, HttpMethod.Put, editor, new { dni = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.False(await admin.GetFromJsonAsync<bool>(editor));
        Assert.Equal("DniNotFound", (await Enter("23456789")).Reason);
    }

    [Fact]
    public async Task ReceptionDni_ReportsEachRejectionReasonWithoutNamesAndIsolatesGyms()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = Scope(app, out var db);
        var price = await db.GymPassPrices.SingleAsync(p => p.GymId == 1);
        db.Alumnos.AddRange(
            new Student { Id = 3, GymId = 1, FirstName = "Ina", LastName = "Ctiva", Email = "INA@EXAMPLE.INVALID", IsActive = false, DniLookup = TestDni.Lookup.Compute(1, "30000001") },
            new Student { Id = 4, GymId = 1, FirstName = "Sin", LastName = "Pago", Email = "SIN@EXAMPLE.INVALID", DniLookup = TestDni.Lookup.Compute(1, "30000002") },
            new Student { Id = 5, GymId = 1, FirstName = "Fut", LastName = "Ura", Email = "FUT@EXAMPLE.INVALID", DniLookup = TestDni.Lookup.Compute(1, "30000003") },
            new Student { Id = 6, GymId = 1, FirstName = "Por", LastName = "Vencer", Email = "POR@EXAMPLE.INVALID", DniLookup = TestDni.Lookup.Compute(1, "30000004") });
        (await db.Gimnasios.SingleAsync(g => g.Id == 1)).ReceptionWarningDays = 3;
        var foreign = await db.Alumnos.SingleAsync(s => s.Id == 2);
        foreign.DniLookup = TestDni.Lookup.Compute(foreign.GymId, "30000005");
        var future = new DateOnly(2026, 12, 20);
        db.Payments.AddRange(
            new Payment { GymId = 1, StudentId = 5, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents, PaidOn = new DateOnly(2026, 12, 6),
                Method = PaymentMethod.Cash, ExtensionStart = future, CoverageStart = future, CoverageEndExclusive = future.AddMonths(1), ActorId = "GymAdmin",
                CreatedAt = app.Clock.Now, IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture" },
            new Payment { GymId = 1, StudentId = 6, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents, PaidOn = new DateOnly(2026, 11, 7),
                Method = PaymentMethod.Cash, ExtensionStart = new DateOnly(2026, 11, 7), CoverageStart = new DateOnly(2026, 11, 7),
                CoverageEndExclusive = new DateOnly(2026, 12, 7), ActorId = "GymAdmin",
                CreatedAt = app.Clock.Now, IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture" });
        await db.SaveChangesAsync();

        var inactive = await EnterDniAsync(app, trainer, "30000001");
        Assert.Equal((false, "InactiveStudent", "Ficha inactiva", (string?)null), (inactive.Admitted, inactive.Reason, inactive.Message, inactive.FirstName));
        var unpaid = await EnterDniAsync(app, trainer, "30.000.002");
        Assert.Equal((false, "NoPayment", "Sin pagos registrados"), (unpaid.Admitted, unpaid.Reason, unpaid.Message));
        var notStarted = await EnterDniAsync(app, trainer, "30000003");
        Assert.Equal((false, "CoverageNotStarted", "La cuota todavía no empezó"), (notStarted.Admitted, notStarted.Reason, notStarted.Message));
        var expiring = await EnterDniAsync(app, trainer, "30000004");
        Assert.Equal((true, "CoverageExpiringSoon", "Cuota por vencer", "Por"), (expiring.Admitted, expiring.Reason, expiring.Message, expiring.FirstName));
        foreach (var rejected in new[] { inactive, unpaid, notStarted }) Assert.DoesNotContain("\"firstName\":\"", rejected.Raw);
        Assert.Equal("DniNotFound", (await EnterDniAsync(app, trainer, "30000005")).Reason);
        Assert.Equal(0, await db.ReceptionAttempts.CountAsync(attempt => attempt.StudentId == 2));
    }

    [Fact]
    public async Task ReceptionDni_RejectsDuplicateAndUnauthorizedAssignmentsInTheSelectedGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = Scope(app, out var db);
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Other", LastName = "Local", Email = "OTHER@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        using var assigned = await SendAsync(admin, HttpMethod.Put, "/api/students/1/dni", new { dni = "12345678" });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        using var duplicate = await SendAsync(admin, HttpMethod.Put, "/api/students/3/dni", new { dni = "12.345.678" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var foreign = await SendAsync(admin, HttpMethod.Put, "/api/students/2/dni", new { dni = "98765432" });
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var denied = await SendAsync(trainer, HttpMethod.Put, "/api/students/3/dni", new { dni = "98765432" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var missing = await SendAsync(admin, HttpMethod.Put, "/api/students/1/dni", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.True(await admin.GetFromJsonAsync<bool>("/api/students/1/dni"));
        Assert.False(await admin.GetFromJsonAsync<bool>("/api/students/3/dni"));
    }
}
