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

public sealed class ReceptionHistoryHttpTests
{
    private const string History = "/api/reception/attempts";
    private const string Summary = "/api/reception/summary";

    [Fact]
    public async Task LinkPayment_RequiresCsrfAndMatchingFicha_AndCountsOnlyTheExplicitNonVoidedLink()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var day = new DateOnly(2026, 11, 15);
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 15, 0, 0, TimeSpan.Zero);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var rejected = Attempt(1, 1, day, app.Clock.Now, ReceptionReason.NoPayment);
        var second = Attempt(1, 1, day, app.Clock.Now, ReceptionReason.CoverageExpired);
        var admitted = Attempt(1, 1, day, app.Clock.Now, ReceptionReason.PaidCoverage);
        var foreign = Attempt(2, 2, day, app.Clock.Now, ReceptionReason.NoPayment);
        var otherFicha = Attempt(1, 3, day, app.Clock.Now, ReceptionReason.NoPayment);
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Other", LastName = "Ficha" });
        db.ReceptionAttempts.AddRange(rejected, second, admitted, foreign, otherFicha);
        await db.SaveChangesAsync();

        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        using var created = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payment = await created.Content.ReadFromJsonAsync<JsonElement>();
        var paymentId = payment.GetProperty("id").GetInt64();
        Assert.Equal(0L, (await admin.GetFromJsonAsync<JsonElement>(Summary)).GetProperty("doorCollectedCents").GetInt64());

        string LinkPath(long attemptId) => $"{History}/{attemptId}/payments/{paymentId}";
        using var missingCsrf = await trainer.PutAsync(LinkPath(rejected.Id), null);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        var token = (await trainer.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        async Task<HttpStatusCode> LinkAsync(long attemptId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, LinkPath(attemptId));
            request.Headers.Add("X-CSRF-TOKEN", token);
            using var response = await trainer.SendAsync(request);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync(foreign.Id));
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync(otherFicha.Id));
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(admitted.Id));
        var before = await GetPageAsync(admin, "", day, 1, 20, 4);
        var selectedId = Assert.Single(before, item => item.GetProperty("reason").GetString() == "NoPayment" &&
            item.GetProperty("studentId").GetInt32() == 1).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(selectedId));
        Assert.Equal(HttpStatusCode.NoContent, await LinkAsync(selectedId));
        Assert.Equal(HttpStatusCode.Conflict, await LinkAsync(second.Id));
        var link = await db.Set<ReceptionPaymentLink>().AsNoTracking().SingleAsync();
        Assert.Equal((rejected.Id, paymentId, "Trainer", app.Clock.Now), (link.AttemptId, link.PaymentId, link.LinkedBy, link.LinkedAt));
        Assert.Equal(payment.GetProperty("amountCents").GetInt64(),
            (await admin.GetFromJsonAsync<JsonElement>(Summary)).GetProperty("doorCollectedCents").GetInt64());

        using var voided = await app.PostAsync(admin, $"/api/payments/students/1/{paymentId}/void", new { reason = "Correction" });
        Assert.Equal(HttpStatusCode.NoContent, voided.StatusCode);
        Assert.Equal(0L, (await admin.GetFromJsonAsync<JsonElement>(Summary)).GetProperty("doorCollectedCents").GetInt64());
        var after = await GetPageAsync(admin, "", day, 1, 20, 4);
        var item = Assert.Single(after, row => row.GetProperty("id").GetInt64() == selectedId);
        Assert.False(item.GetProperty("admitted").GetBoolean());
        Assert.Equal("NoPayment", item.GetProperty("reason").GetString());
        Assert.Equal(paymentId, item.GetProperty("linkedPaymentId").GetInt64());
    }

    [Fact]
    public async Task History_PagesStoredLocalAttemptsByOccurrenceAndRecordingOrder_WithCurrentFichaName()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = new DateTimeOffset(2026, 11, 15, 2, 59, 59, TimeSpan.Zero);
        var day = new DateOnly(2026, 11, 14);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var tie = app.Clock.Now.AddMinutes(-1);
        db.ReceptionAttempts.AddRange(
            Attempt(1, 1, day, tie, ReceptionReason.NoPayment),
            Attempt(1, 1, day, tie, ReceptionReason.PaidCoverage),
            Attempt(1, 1, day, tie.AddTicks(-1), ReceptionReason.InactiveStudent),
            Attempt(1, 1, day.AddDays(1), tie, ReceptionReason.CoverageNotStarted),
            Attempt(2, 2, day, tie, ReceptionReason.CoverageExpired));
        await db.SaveChangesAsync();
        await db.Alumnos.Where(student => student.Id == 1).ExecuteUpdateAsync(change => change.SetProperty(student => student.LastName, "Renamed"));

        var first = await GetPageAsync(admin, "?pageSize=1&gymId=2&businessDate=2026-11-15", day, 1, 1, 3);
        AssertItem(Assert.Single(first), 1, "Ana Renamed", tie, true, "PaidCoverage");
        var second = await GetPageAsync(admin, "?page=2&pageSize=1", day, 2, 1, 3);
        AssertItem(Assert.Single(second), 1, "Ana Renamed", tie, false, "NoPayment");
        var third = await GetPageAsync(admin, "?page=3&pageSize=1", day, 3, 1, 3);
        AssertItem(Assert.Single(third), 1, "Ana Renamed", tie.AddTicks(-1), false, "InactiveStudent");
        Assert.Empty(await GetPageAsync(admin, "?page=4&pageSize=1", day, 4, 1, 3));
        Assert.Empty(await GetPageAsync(admin, "?page=2147483647&pageSize=1", day, int.MaxValue, 1, 3));

        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        var nextDay = await GetPageAsync(admin, "?pageSize=100", day.AddDays(1), 1, 100, 1);
        AssertItem(Assert.Single(nextDay), 1, "Ana Renamed", tie, false, "CoverageNotStarted");
    }

    [Fact]
    public async Task History_RequiresSelectedGymAdministrator_WithoutPlatformOrStaleSessionBypass()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var firstGymAdmin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var day = new DateOnly(2026, 11, 15);
        db.GymMemberships.Add(new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
        db.ReceptionAttempts.Add(Attempt(2, 2, day, app.Clock.Now, ReceptionReason.NoPayment));
        await db.SaveChangesAsync();
        using var unselected = await app.LoginAsync(AccountRole.GymAdmin);

        await AssertDeniedAsync(anonymous, HttpStatusCode.Unauthorized);
        foreach (var client in new[] { trainer, student, platform, unselected })
            await AssertDeniedAsync(client, HttpStatusCode.Forbidden);

        Assert.Empty(await GetPageAsync(firstGymAdmin, "", day, 1, 20, 0));
        using var selection = await app.PostAsync(unselected, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        var selected = await GetPageAsync(unselected, "?gymId=1", day, 1, 20, 1);
        AssertItem(Assert.Single(selected), 2, "Ana Foreign", app.Clock.Now, false, "NoPayment");
        await db.GymMemberships.Where(membership => membership.GymId == 2 && membership.AccountId == "GymAdmin")
            .ExecuteUpdateAsync(change => change.SetProperty(membership => membership.Revision, Guid.NewGuid()));
        await AssertDeniedAsync(unselected, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("?page=0", "Page")]
    [InlineData("?pageSize=0", "PageSize")]
    [InlineData("?pageSize=101", "PageSize")]
    [InlineData("?pageSize=invalid", "PageSize")]
    [InlineData("?page=2147483647&pageSize=2", null)]
    public async Task History_RejectsInvalidPagingInSpanishWithoutRecordingAnAttempt(string query, string? field)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var response = await admin.GetAsync(History + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        if (field is not null)
        {
            Assert.Equal("La solicitud contiene datos no válidos.", body.GetProperty("title").GetString());
            var error = Assert.Single(body.GetProperty("errors").EnumerateObject());
            Assert.Equal(field, error.Name, ignoreCase: true);
            Assert.Equal("El valor proporcionado no es válido.", Assert.Single(error.Value.EnumerateArray()).GetString());
        }
        else
        {
            Assert.Equal("La paginación del historial de recepción no es válida.", body.GetProperty("title").GetString());
        }
        Assert.False(body.TryGetProperty("detail", out _));
        Assert.Empty(await GetPageAsync(admin, "", new DateOnly(2026, 11, 15), 1, 20, 0));
        using var firstAttempt = await app.PostAsync(admin, "/api/reception/students/1/attempts", null);
        Assert.Equal(HttpStatusCode.OK, firstAttempt.StatusCode);
        Assert.Equal(1, (await firstAttempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64());
    }

    private static ReceptionAttempt Attempt(int gymId, int studentId, DateOnly day, DateTimeOffset time, ReceptionReason reason) =>
        new() { GymId = gymId, StudentId = studentId, BusinessDate = day, OccurredAt = time, ActorId = "Trainer", Reason = reason };

    private static async Task AssertDeniedAsync(HttpClient client, HttpStatusCode status)
    {
        using var response = await client.GetAsync(History + "?role=GymAdmin&gymId=2");
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement[]> GetPageAsync(HttpClient client, string query, DateOnly day, int page, int pageSize, int count)
    {
        using var response = await client.GetAsync(History + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "businessDate", "items", "page", "pageSize", "totalCount" }, body.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(day, body.GetProperty("businessDate").Deserialize<DateOnly>());
        Assert.Equal(page, body.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(count, body.GetProperty("totalCount").GetInt32());
        return body.GetProperty("items").EnumerateArray().ToArray();
    }

    private static void AssertItem(JsonElement item, int studentId, string studentName, DateTimeOffset occurredAt, bool admitted, string reason)
    {
        Assert.Equal(new[] { "actorId", "admitted", "id", "linkedPaymentId", "occurredAt", "reason", "studentId", "studentName" }, item.EnumerateObject().Select(property => property.Name).Order());
        Assert.True(item.GetProperty("id").GetInt64() > 0);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("linkedPaymentId").ValueKind);
        Assert.Equal(studentId, item.GetProperty("studentId").GetInt32());
        Assert.Equal(studentName, item.GetProperty("studentName").GetString());
        Assert.Equal("Trainer", item.GetProperty("actorId").GetString());
        Assert.True(occurredAt.EqualsExact(item.GetProperty("occurredAt").GetDateTimeOffset()));
        Assert.Equal(admitted, item.GetProperty("admitted").GetBoolean());
        Assert.Equal(reason, item.GetProperty("reason").GetString());
    }
}
