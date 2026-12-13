using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task VisitDeclineReport_FiltersAndPagesCompletedVisitsForSelectedAdmin()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2026, 12, 1);
        using (var scope = Scope(app, out var db))
        {
            foreach (var id in new[] { 31, 32, 33 })
                db.Alumnos.Add(new Student { Id = id, GymId = 1, FirstName = "Test", LastName = $"Student {id}", Email = $"visit-{id}@example.invalid" });
            await db.SaveChangesAsync();
            void Visit(int id, int daysAgo, ReceptionReason reason = ReceptionReason.PaidCoverage) =>
                db.ReceptionAttempts.Add(new ReceptionAttempt { GymId = 1, StudentId = id, BusinessDate = today.AddDays(-daysAgo),
                    OccurredAt = app.Clock.Now.AddDays(-daysAgo), ActorId = "Trainer", Reason = reason });
            Visit(1, 28); Visit(1, 14 + 1); Visit(1, 1, ReceptionReason.NoPayment); Visit(1, 0);
            Visit(31, 21); Visit(31, 15); Visit(31, 14, ReceptionReason.DayPass);
            Visit(32, 15);
            Visit(33, 20); Visit(33, 15); Visit(33, 14); Visit(33, 1);
            await db.SaveChangesAsync();
        }
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string path = "/api/students/dropout-risk/report?pageSize=1";
        using var denied = await trainer.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var first = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        var page = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, page.GetProperty("totalCount").GetInt64());
        var high = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(1, high.GetProperty("studentId").GetInt32());
        Assert.Equal("high", high.GetProperty("riskLevel").GetString());
        Assert.Equal("2026-12-01", high.GetProperty("lastVisitDate").GetString());
        Assert.Equal(new long[] { 1, 1, 0, 0 }, high.GetProperty("weeklyVisits").EnumerateArray().Select(v => v.GetInt64()));
        using var second = await admin.GetAsync(path + "&page=2");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var medium = Assert.Single((await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray());
        Assert.Equal(31, medium.GetProperty("studentId").GetInt32());
        Assert.Equal("medium", medium.GetProperty("riskLevel").GetString());
        Assert.Equal(new long[] { 0, 2, 1, 0 }, medium.GetProperty("weeklyVisits").EnumerateArray().Select(v => v.GetInt64()));
    }
}
