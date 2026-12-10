using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task StudentRetention_ReportUsesOpeningCohortAndCountsReactivationAtClose()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var cutoff = new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
        using (var scope = Scope(app, out var db))
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StudentMovementCoverage (Id, StartedAt) VALUES (1, {cutoff})");
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        app.Clock.Now = cutoff.AddDays(2);
        using var joinedBefore = await app.PostAsync(admin, "/api/students",
            new { nombre = "Test", apellido = "Before", email = "retention-before@example.invalid" });
        Assert.Equal(HttpStatusCode.Created, joinedBefore.StatusCode);
        var id = (await joinedBefore.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        app.Clock.Now = cutoff.AddDays(3);
        using var firstDrop = await SendAsync(admin, HttpMethod.Patch, "/api/students/1/deactivate");
        Assert.Equal(HttpStatusCode.OK, firstDrop.StatusCode);
        using var secondDrop = await SendAsync(admin, HttpMethod.Patch, $"/api/students/{id}/deactivate");
        Assert.Equal(HttpStatusCode.OK, secondDrop.StatusCode);
        using var newStudent = await app.PostAsync(admin, "/api/students",
            new { nombre = "Test", apellido = "New", email = "retention-new@example.invalid" });
        Assert.Equal(HttpStatusCode.Created, newStudent.StatusCode);
        app.Clock.Now = cutoff.AddDays(4);
        using var retained = await SendAsync(admin, HttpMethod.Patch, "/api/students/1/reactivate");
        Assert.Equal(HttpStatusCode.OK, retained.StatusCode);
        app.Clock.Now = cutoff.AddDays(5);
        using var afterClose = await SendAsync(admin, HttpMethod.Patch, $"/api/students/{id}/reactivate");
        Assert.Equal(HttpStatusCode.OK, afterClose.StatusCode);

        const string path = "/api/students/retention/report?from=2026-11-15&to=2026-11-16";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var response = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        var current = report.GetProperty("current");
        Assert.Equal(2, current.GetProperty("openingActive").GetInt64());
        Assert.Equal(1, current.GetProperty("retainedActive").GetInt64());
        Assert.Equal(50m, current.GetProperty("retentionPercent").GetDecimal());
        Assert.Equal(100m, report.GetProperty("previous").GetProperty("retentionPercent").GetDecimal());
        Assert.Equal(-50m, report.GetProperty("changePercentagePoints").GetDecimal());

        using var partial = await admin.GetAsync("/api/students/retention/report?from=2026-11-12&to=2026-11-13");
        Assert.Equal(HttpStatusCode.OK, partial.StatusCode);
        var partialReport = await partial.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, partialReport.GetProperty("current").GetProperty("retentionPercent").ValueKind);
        Assert.Equal(JsonValueKind.Null, partialReport.GetProperty("changePercentagePoints").ValueKind);
    }

    [Fact]
    public async Task StudentMovements_ReportCountsRealTransitionsAndOmitsUncoveredMonths()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var cutoff = new DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero);
        using (var scope = Scope(app, out var db))
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO StudentMovementCoverage (Id, StartedAt) VALUES (1, {cutoff})");
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        app.Clock.Now = cutoff.AddDays(1);
        using var created = await app.PostAsync(admin, "/api/students",
            new { nombre = "Test", apellido = "Student", email = "movements@example.invalid" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var first = await SendAsync(admin, HttpMethod.Patch, $"/api/students/{id}/deactivate");
        using var repeated = await SendAsync(admin, HttpMethod.Patch, $"/api/students/{id}/deactivate");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);

        app.Clock.Now = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
        using var reactivated = await SendAsync(admin, HttpMethod.Patch, $"/api/students/{id}/reactivate");
        Assert.Equal(HttpStatusCode.OK, reactivated.StatusCode);
        const string path = "/api/students/movements/report?from=2026-10-01&to=2027-01-07";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var response = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var report = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(cutoff, report.GetProperty("recordingStartedAt").GetDateTimeOffset());
        Assert.Equal(1, report.GetProperty("netActiveChange").GetInt64());
        Assert.Equal(new[] { ("2026-11-12", 1L, 1L, 0L), ("2026-12-01", 0L, 0L, 1L), ("2027-01-01", 0L, 0L, 0L) },
            report.GetProperty("months").EnumerateArray().Select(month => (month.GetProperty("from").GetString()!,
                month.GetProperty("registrations").GetInt64(), month.GetProperty("deactivations").GetInt64(),
                month.GetProperty("reactivations").GetInt64())).ToArray());
    }
}
