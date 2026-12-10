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

public sealed class ClassBookingReadHttpTests
{
    private const string Bookings = "/api/student/me/classes/bookings";
    private const string Agenda = "/api/student/me/classes?from=2026-12-04T00:00:00Z&to=2026-12-05T00:00:00Z";
    private const string CoverageRequired = "Se requiere cobertura de pagos vigente.";
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExpiredStudentCanReadAndReleaseOwnSeat_ButCannotReserveOrReadAgenda()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = new DateTimeOffset(2026, 12, 4, 2, 59, 59, TimeSpan.Zero);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var price = await db.GymPassPrices.SingleAsync(p => p.GymId == 1);
            var start = new DateOnly(2026, 11, 15);
            db.Payments.Add(new Payment
            {
                GymId = 1, StudentId = 1, Sequence = 1, PriceId = price.Id, AmountCents = price.AmountCents,
                PaidOn = start, Method = PaymentMethod.Cash, ExtensionStart = start, CoverageStart = start,
                CoverageEndExclusive = new DateOnly(2026, 12, 4), ActorId = "GymAdmin", CreatedAt = app.Clock.Now,
                IdempotencyKey = Guid.NewGuid().ToString("N"), RequestFingerprint = "fixture"
            });
            await db.SaveChangesAsync();
        }

        using var scheduled = await app.PostAsync(admin, "/api/classes", new
        {
            name = "Fuerza", startsAt = Start, endsAt = Start.AddHours(1), capacity = 1, trainerAccountId = "Trainer"
        });
        Assert.Equal(HttpStatusCode.Created, scheduled.StatusCode);
        var id = (await scheduled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var booking = $"/api/student/me/classes/{id}/booking";
        using var reserve = await app.PostAsync(student, booking, null);
        Assert.Equal(HttpStatusCode.NoContent, reserve.StatusCode);
        using var coveredAgenda = await student.GetAsync(Agenda);
        Assert.Equal(HttpStatusCode.OK, coveredAgenda.StatusCode);
        Assert.Equal(1, (await coveredAgenda.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt32());

        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        await ExpectProblemAsync(student.GetAsync(Agenda), HttpStatusCode.Forbidden, CoverageRequired);
        await ExpectProblemAsync(app.PostAsync(student, booking, null), HttpStatusCode.Forbidden, CoverageRequired);
        var own = Assert.Single((await ReadAsync(student)).GetProperty("items").EnumerateArray());
        Assert.Equal(new[] { "classId", "endsAt", "name", "room", "startsAt" }, own.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(id, own.GetProperty("classId").GetGuid());
        Assert.Equal("Fuerza", own.GetProperty("name").GetString());
        Assert.Equal(Start, own.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(Start.AddHours(1), own.GetProperty("endsAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, own.GetProperty("room").ValueKind);

        using var withoutCsrf = await student.DeleteAsync(booking);
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        Assert.Equal(id, Assert.Single((await ReadAsync(student)).GetProperty("items").EnumerateArray()).GetProperty("classId").GetGuid());
        using var request = new HttpRequestMessage(HttpMethod.Delete, booking);
        request.Headers.Add("X-CSRF-TOKEN", (await student.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString());
        using var cancelled = await student.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, cancelled.StatusCode);
        Assert.Empty(await cancelled.Content.ReadAsStringAsync());
        Assert.Empty((await ReadAsync(student)).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ReadRequiresLiveSelectedStudentSession()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(Membership(2, "Student", AccountRole.Student));
            await db.SaveChangesAsync();
        }
        using var unselected = await app.LoginAsync(AccountRole.Student);
        await ExpectEmptyAsync(anonymous, HttpStatusCode.Unauthorized);
        foreach (var client in new[] { admin, trainer, platform, unselected })
            await ExpectEmptyAsync(client, HttpStatusCode.Forbidden);
        Assert.Empty((await ReadAsync(student)).GetProperty("items").EnumerateArray());

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.GymMemberships.Where(m => m.GymId == 1 && m.AccountId == "Student")
                .ExecuteUpdateAsync(update => update.SetProperty(m => m.Revision, Guid.NewGuid()));
        }
        await ExpectEmptyAsync(student, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ReadFiltersByLiveFichaAndGym_ByActiveBookingAndByStrictlyFutureUncancelledClass()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        app.Clock.Now = Start;
        using var student = await app.LoginAsync(AccountRole.Student);
        var own = Guid.NewGuid();
        var foreign = Guid.NewGuid();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.AddRange(Membership(2, "Student", AccountRole.Student), Membership(2, "Trainer", AccountRole.Trainer));
            var otherFicha = await db.Alumnos.SingleAsync(s => s.Id == 2);
            otherFicha.AccountId = "Student";
            db.Alumnos.Add(new Student { GymId = 1, Id = 3, FirstName = "Other", LastName = "Student", Email = "other@example.invalid" });
            await db.SaveChangesAsync();
            SeedBooking(db, own, 1, 1, Start.AddTicks(1));
            SeedBooking(db, foreign, 2, 2, Start.AddTicks(1));
            SeedBooking(db, Guid.NewGuid(), 1, 3, Start.AddHours(2));
            SeedBooking(db, Guid.NewGuid(), 1, 1, Start.AddTicks(-1));
            SeedBooking(db, Guid.NewGuid(), 1, 1, Start);
            SeedBooking(db, Guid.NewGuid(), 1, 1, Start.AddHours(3), released: true);
            SeedBooking(db, Guid.NewGuid(), 1, 1, Start.AddHours(4), cancelled: true);
            await db.SaveChangesAsync();
        }
        var item = Assert.Single((await ReadAsync(student, "?gymId=2&studentId=3&accountId=Trainer&role=GymAdmin"))
            .GetProperty("items").EnumerateArray());
        Assert.Equal(own, item.GetProperty("classId").GetGuid());
        Assert.Equal("Sala 2", item.GetProperty("room").GetString());
        using var otherGym = await app.LoginAsync(AccountRole.Student);
        using var selection = await app.PostAsync(otherGym, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        Assert.Equal(foreign, Assert.Single((await ReadAsync(otherGym)).GetProperty("items").EnumerateArray()).GetProperty("classId").GetGuid());

        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Alumnos.Where(s => s.GymId == 1 && s.Id == 1)
                .ExecuteUpdateAsync(update => update.SetProperty(s => s.AccountId, (string?)null));
        }
        Assert.Empty((await ReadAsync(student)).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task ReadIsBoundedAndOrderedAcrossPages()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        var ids = Enumerable.Range(1, 101).Select(i => new Guid(i, 0, 0, new byte[8])).ToArray();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            foreach (var (id, index) in ids.Select((id, index) => (id, index)).Reverse())
                SeedBooking(db, id, 1, 1, Start.AddHours(index / 2));
            await db.SaveChangesAsync();
        }
        var defaults = await ReadAsync(student);
        Assert.Equal(new[] { "hasMore", "items", "page", "pageSize" }, defaults.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(1, defaults.GetProperty("page").GetInt32());
        Assert.Equal(50, defaults.GetProperty("pageSize").GetInt32());
        Assert.True(defaults.GetProperty("hasMore").GetBoolean());
        Assert.Equal(ids[..50], ItemIds(defaults));
        var first = await ReadAsync(student, "?pageSize=100");
        Assert.True(first.GetProperty("hasMore").GetBoolean());
        Assert.Equal(ids[..100], ItemIds(first));
        var last = await ReadAsync(student, "?page=2&pageSize=100");
        Assert.Equal(2, last.GetProperty("page").GetInt32());
        Assert.Equal(100, last.GetProperty("pageSize").GetInt32());
        Assert.False(last.GetProperty("hasMore").GetBoolean());
        Assert.Equal(ids[100..], ItemIds(last));
        var empty = await ReadAsync(student, "?page=100000&pageSize=1");
        Assert.Empty(ItemIds(empty));
        Assert.False(empty.GetProperty("hasMore").GetBoolean());
        foreach (var query in new[] { "page=0", "page=100001", "pageSize=0", "pageSize=101" })
            await ExpectProblemAsync(student.GetAsync($"{Bookings}?{query}"), HttpStatusCode.BadRequest, "La paginación de reservas no es válida.");
        await ExpectProblemAsync(student.GetAsync(Bookings + "?page=invalid"), HttpStatusCode.BadRequest, "La solicitud contiene datos no válidos.");
        Assert.Equal(ids[..50], ItemIds(await ReadAsync(student)));
    }

    private static Guid[] ItemIds(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("classId").GetGuid()).ToArray();

    private static GymMembership Membership(int gym, string actor, AccountRole role) =>
        new() { GymId = gym, AccountId = actor, Role = role, IsAccepted = true, IsEnabled = true };

    private static void SeedBooking(StaticXDbContext db, Guid id, int gym, int student, DateTimeOffset startsAt,
        bool released = false, bool cancelled = false)
    {
        db.GymClassSessions.Add(new GymClassSession
        {
            Id = id, GymId = gym, TrainerAccountId = "Trainer", Name = "Fuerza", Room = "Sala 2", Capacity = 1,
            StartsAt = startsAt, EndsAt = startsAt.AddHours(1), Revision = Guid.NewGuid(), IsCancelled = cancelled
        });
        db.ClassBookings.Add(new ClassBooking
        {
            Id = Guid.NewGuid(), GymId = gym, ClassId = id, StudentId = student,
            ReservedAt = startsAt.AddDays(-1), ReleasedAt = released ? startsAt.AddHours(-1) : null
        });
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string query = "")
    {
        using var response = await client.GetAsync(Bookings + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("X-Class-Revision"));
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task ExpectEmptyAsync(HttpClient client, HttpStatusCode status)
    {
        using var response = await client.GetAsync(Bookings);
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Empty(await response.Content.ReadAsStringAsync());
    }

    private static async Task ExpectProblemAsync(Task<HttpResponseMessage> request, HttpStatusCode status, string title)
    {
        using var response = await request;
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(title, problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
        Assert.False(response.Headers.Contains("X-Class-Revision"));
    }
}
