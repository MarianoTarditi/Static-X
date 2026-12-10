using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionVisitHttpTests
{
    [Fact]
    public async Task Occupancy_CountsOneOpenVisitPerStudent_AndOldExitCannotCloseReentry()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string attempts = "/api/reception/students/1/attempts";
        const string occupants = "/api/reception/occupants";
        app.Clock.Now = new DateTimeOffset(2026, 11, 16, 2, 59, 0, TimeSpan.Zero);

        using var denial = await app.PostAsync(trainer, attempts, null);
        Assert.Equal(HttpStatusCode.OK, denial.StatusCode);
        Assert.False((await denial.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("admitted").GetBoolean());
        Assert.Equal(0, await OccupancyAsync(admin));
        using var payment = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        using var first = await app.PostAsync(trainer, attempts, null);
        using var duplicate = await app.PostAsync(trainer, attempts, null);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal(1, await OccupancyAsync(admin));
        var open = Assert.Single(await trainer.GetFromJsonAsync<JsonElement[]>(occupants) ?? []);
        var visit = open.GetProperty("visitId").GetInt64();
        Assert.Equal((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64(), visit);

        app.Clock.Now = app.Clock.Now.AddMinutes(2);
        Assert.Equal(1, await OccupancyAsync(admin));
        var path = $"/api/reception/visits/{visit}/exit";
        using var noCsrf = await trainer.PutAsync(path, null);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        var exitedAt = app.Clock.Now;
        Assert.Equal(HttpStatusCode.NoContent, await ExitAsync(trainer, path));
        Assert.Equal(0, await OccupancyAsync(admin));

        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        using var reentry = await app.PostAsync(trainer, attempts, null);
        Assert.Equal(HttpStatusCode.OK, reentry.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await ExitAsync(admin, path));
        Assert.Equal(1, await OccupancyAsync(admin));
        var newOpen = Assert.Single(await trainer.GetFromJsonAsync<JsonElement[]>(occupants) ?? []);
        Assert.NotEqual(visit, newOpen.GetProperty("visitId").GetInt64());

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var closed = await db.Set<ReceptionVisit>().SingleAsync(row => row.OpeningAttemptId == visit);
        Assert.Equal((exitedAt, "Trainer"), (closed.ExitedAt, closed.ExitedBy));
    }

    [Fact]
    public async Task Occupancy_ExcludesAndCannotCloseAnotherGymsVisit()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var foreign = new ReceptionVisit
        {
            GymId = 2, StudentId = 2,
            OpeningAttempt = new ReceptionAttempt
            {
                GymId = 2, StudentId = 2, OccurredAt = app.Clock.Now, BusinessDate = new DateOnly(2026, 11, 15),
                ActorId = "Trainer", Reason = ReceptionReason.PaidCoverage
            }
        };
        db.Set<ReceptionVisit>().Add(foreign);
        await db.SaveChangesAsync();

        Assert.Empty(await admin.GetFromJsonAsync<JsonElement[]>("/api/reception/occupants") ?? []);
        Assert.Equal(0, await OccupancyAsync(admin));
        Assert.Equal(HttpStatusCode.NotFound, await ExitAsync(admin, $"/api/reception/visits/{foreign.OpeningAttemptId}/exit"));
        Assert.Null(await db.Set<ReceptionVisit>().Select(row => row.ExitedAt).SingleAsync());
    }

    private static async Task<int> OccupancyAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement>("/api/reception/summary")).GetProperty("currentOccupancy").GetInt32();

    private static async Task<HttpStatusCode> ExitAsync(HttpClient client, string path)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, path);
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
