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

public sealed class ClassScheduleReadHttpTests
{
    private const string Staff = "/api/classes";
    private const string Student = "/api/student/me/classes";
    private const string Window = "?from=2026-12-04T09:00:00-03:00&to=2026-12-04T15:00:00Z";
    private const string Invalid = "El intervalo o la paginación de la agenda no son válidos.";
    private const string Coverage = "Se requiere cobertura de pagos vigente.";

    [Fact]
    public async Task TrainerAgenda_OnlyReturnsAssignedClassesInTheSelectedGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        await AddForeignMembershipsAsync(app);
        const string route = "/api/trainer/me/classes";
        await AssertEmptyErrorAsync(admin, route, HttpStatusCode.Forbidden);
        Assert.Empty(await ItemsAsync(trainer, route + Window));

        var own = await SaveAsync(app, admin, "Fuerza", "12:00", "13:00", room: "Sala 1");
        var cancelled = await SaveAsync(app, admin, "Movilidad", "13:00", "14:00");
        using var cancel = await ChangeAsync(admin, HttpMethod.Post, $"{Staff}/{Id(cancelled)}/cancel", cancelled, null);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { Id = "OtherTrainer", Email = "other-trainer@example.invalid", NormalizedEmail = "OTHER-TRAINER@EXAMPLE.INVALID" });
        db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "OtherTrainer", Role = AccountRole.Trainer });
        var start = new DateTimeOffset(2026, 12, 4, 12, 30, 0, TimeSpan.Zero);
        db.GymClassSessions.AddRange(
            new GymClassSession { Id = Guid.NewGuid(), Revision = Guid.NewGuid(), GymId = 1, TrainerAccountId = "OtherTrainer", Name = "Other coach", Capacity = 8, StartsAt = start, EndsAt = start.AddHours(1) },
            new GymClassSession { Id = Guid.NewGuid(), Revision = Guid.NewGuid(), GymId = 2, TrainerAccountId = "Trainer", Name = "Other gym", Capacity = 8, StartsAt = start, EndsAt = start.AddHours(1) });
        await db.SaveChangesAsync();

        var first = Assert.Single(await ItemsAsync(trainer, route + Window + "&gymId=2&trainerAccountId=OtherTrainer", pageSize: 1, total: 2));
        Assert.Equal(Id(own), Id(first));
        Assert.Equal("Sala 1", first.GetProperty("room").GetString());
        Assert.False(first.GetProperty("isCancelled").GetBoolean());
        var second = Assert.Single(await ItemsAsync(trainer, route + Window, page: 2, pageSize: 1, total: 2));
        Assert.Equal(Id(cancelled), Id(second));
        Assert.True(second.GetProperty("isCancelled").GetBoolean());

        await db.GymMemberships.Where(row => row.GymId == 1 && row.AccountId == "Trainer")
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.Revision, Guid.NewGuid()));
        await AssertEmptyErrorAsync(trainer, route, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Agendas_RequireTheirOwnSelectedLiveMembership()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var anonymous = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        await AddForeignMembershipsAsync(app);
        using var unselected = await app.LoginAsync(AccountRole.GymAdmin);
        foreach (var route in new[] { Staff, Student })
        {
            await AssertEmptyErrorAsync(anonymous, route, HttpStatusCode.Unauthorized);
            foreach (var denied in new[] { trainer, platform, unselected, route == Staff ? student : admin })
                await AssertEmptyErrorAsync(denied, route, HttpStatusCode.Forbidden);
        }

        Assert.Empty(await ItemsAsync(admin, Staff + Window));
        await PayAsync(app, admin);
        Assert.Empty(await ItemsAsync(student, Student + Window));
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var studentMembership = await db.GymMemberships.SingleAsync(m => m.AccountId == "Student");
        studentMembership.Revision = Guid.NewGuid();
        await db.SaveChangesAsync();
        await AssertEmptyErrorAsync(student, Student, HttpStatusCode.Unauthorized);
        var gym = await db.Gimnasios.SingleAsync(g => g.Id == 1);
        gym.IsEnabled = false;
        await db.SaveChangesAsync();
        await AssertEmptyErrorAsync(admin, Staff, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task StudentAgenda_UsesLiveCoverageOnTheSameCookie()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var student = await app.LoginAsync(AccountRole.Student);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        await SaveAsync(app, admin, "Fuerza", "12:00", "13:00");
        using var uncovered = await student.GetAsync(Student + Window);
        await AssertProblemAsync(uncovered, HttpStatusCode.Forbidden, Coverage);
        await PayAsync(app, admin);
        Assert.Single(await ItemsAsync(student, Student + Window));
        app.Clock.Now = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        using var expired = await student.GetAsync(Student + Window);
        await AssertProblemAsync(expired, HttpStatusCode.Forbidden, Coverage);
        Assert.Single(await ItemsAsync(admin, Staff + Window));
    }

    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(1, false, 0)]
    [InlineData(1, true, 1)]
    [InlineData(2, false, 0)]
    public async Task StudentAgenda_ReportsNonnegativeAvailabilityFromUnreleasedBookings(int occupied, bool release, int expected)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var occurrence = await SaveAsync(app, admin, "Fuerza", "12:00", "13:00", capacity: 1);
        var otherOccurrence = await SaveAsync(app, admin, "Movilidad", "13:00", "14:00", capacity: 2);
        var booking = $"{Student}/{Id(occurrence)}/booking";
        using (var other = await app.PostAsync(student, $"{Student}/{Id(otherOccurrence)}/booking", null))
            Assert.Equal(HttpStatusCode.NoContent, other.StatusCode);
        if (occupied > 0)
        {
            using var reserved = await app.PostAsync(student, booking, null);
            Assert.Equal(HttpStatusCode.NoContent, reserved.StatusCode);
        }
        if (release)
        {
            var csrf = await student.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Delete, booking);
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
            using var released = await student.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, released.StatusCode);
        }
        if (occupied == 2)
        {
            // Seed an over-capacity snapshot that normal booking writes would reject.
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Otra", LastName = "Persona", Email = "other@example.invalid" });
            db.ClassBookings.Add(new ClassBooking
            {
                Id = Guid.NewGuid(), GymId = 1, ClassId = Id(occurrence), StudentId = 3, ReservedAt = app.Clock.Now
            });
            await db.SaveChangesAsync();
        }

        var item = Assert.Single(await ItemsAsync(student, Student + Window, 1, 1, 2));
        Assert.Equal(Id(occurrence), Id(item));
        Assert.Equal(1, item.GetProperty("capacity").GetInt32());
        Assert.Equal(expected, item.GetProperty("availableSeats").GetInt32());
        var otherItem = Assert.Single(await ItemsAsync(student, Student + Window, 2, 1, 2));
        Assert.Equal(Id(otherOccurrence), Id(otherItem));
        Assert.Equal(1, otherItem.GetProperty("availableSeats").GetInt32());
    }

    [Fact]
    public async Task Agendas_IsolateGymsAndOnlyStaffSeeCancelledHistoryAndAdministrativeFields()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var original = await SaveAsync(app, admin, "Fuerza", "12:00", "13:00", "Sala 2");
        var removed = await SaveAsync(app, admin, "Movilidad", "13:00", "14:00");
        using var cancelledResponse = await ChangeAsync(admin, HttpMethod.Post, $"{Staff}/{Id(removed)}/cancel", removed, null);
        Assert.Equal(HttpStatusCode.OK, cancelledResponse.StatusCode);
        var cancelled = await cancelledResponse.Content.ReadFromJsonAsync<JsonElement>();
        await AddForeignMembershipsAsync(app);
        using var foreign = await app.LoginAsync(AccountRole.GymAdmin);
        using var selected = await app.PostAsync(foreign, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var foreignClass = await SaveAsync(app, foreign, "Otra sede", "12:00", "13:00");
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.ClassBookings.Add(new ClassBooking
            {
                Id = Guid.NewGuid(), GymId = 2, ClassId = Id(foreignClass), StudentId = 2, ReservedAt = app.Clock.Now
            });
            await db.SaveChangesAsync();
        }

        var staff = await ItemsAsync(admin, Staff + Window + "&gymId=2&isCancelled=false");
        Assert.Equal(new[] { original.GetRawText(), cancelled.GetRawText() }, staff.Select(item => item.GetRawText()));
        Assert.All(staff, item => Assert.Equal(
            new[] { "capacity", "endsAt", "id", "isCancelled", "name", "revision", "room", "startsAt", "trainerAccountId" },
            item.EnumerateObject().Select(p => p.Name).Order()));
        Assert.True(staff[1].GetProperty("isCancelled").GetBoolean());
        Assert.NotEqual(removed.GetProperty("revision").GetGuid(), staff[1].GetProperty("revision").GetGuid());
        Assert.Equal(Id(foreignClass), Id(Assert.Single(await ItemsAsync(foreign, Staff + Window + "&gymId=1"))));
        var item = Assert.Single(await ItemsAsync(student, Student + Window + "&gymId=2&includeCancelled=true&role=GymAdmin"));
        Assert.Equal(new[] { "availableSeats", "capacity", "endsAt", "id", "name", "room", "startsAt" }, item.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(12, item.GetProperty("availableSeats").GetInt32());
        Assert.Equal(Id(original), Id(item));
        Assert.Equal("Fuerza", item.GetProperty("name").GetString());
        Assert.Equal("Sala 2", item.GetProperty("room").GetString());
        Assert.Equal(12, item.GetProperty("capacity").GetInt32());
        Assert.Equal("2026-12-04T12:00:00+00:00", item.GetProperty("startsAt").GetString());
        Assert.Equal("2026-12-04T13:00:00+00:00", item.GetProperty("endsAt").GetString());

        using var movedResponse = await ChangeAsync(admin, HttpMethod.Put, $"{Staff}/{Id(original)}", staff[0], Settings("Fuerza", "14:00", "15:00"));
        Assert.Equal(HttpStatusCode.OK, movedResponse.StatusCode);
        var moved = await movedResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(original.GetProperty("revision").GetGuid(), moved.GetProperty("revision").GetGuid());
        Assert.Equal(JsonValueKind.Null, moved.GetProperty("room").ValueKind);
        var updated = Assert.Single(await ItemsAsync(student, Student + Window));
        Assert.Equal(Id(original), Id(updated));
        Assert.Equal("2026-12-04T14:00:00+00:00", updated.GetProperty("startsAt").GetString());
    }

    [Fact]
    public async Task Agendas_IntersectHalfOpenInstantsAndPageInStableChronologicalOrder()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        var late = await SaveAsync(app, admin, "Tarde", "14:30", "15:30");
        await SaveAsync(app, admin, "Después", "15:30", "16:00");
        var early = await SaveAsync(app, admin, "Temprano", "11:30", "12:30");
        await SaveAsync(app, admin, "Antes", "11:00", "11:30");
        var middle = await SaveAsync(app, admin, "Inicial", "13:00", "14:00");
        using var cancellation = await ChangeAsync(admin, HttpMethod.Post, $"{Staff}/{Id(middle)}/cancel", middle, null);
        Assert.Equal(HttpStatusCode.OK, cancellation.StatusCode);
        var replacement = await SaveAsync(app, admin, "Reemplazo", "13:00", "14:00");
        const string window = "?from=2026-12-04T12:00:00Z&to=2026-12-04T15:30:00Z";
        foreach (var route in new[] { Staff, Student })
        {
            var client = route == Staff ? admin : student;
            var whole = (await ItemsAsync(client, route + window)).Select(Id).ToArray();
            Assert.Equal(Id(early), whole[0]);
            Assert.Equal(Id(late), whole[^1]);
            var expectedMiddle = route == Staff ? new[] { Id(middle), Id(replacement) } : new[] { Id(replacement) };
            Assert.Equal(expectedMiddle.Order(), whole[1..^1]);
            for (var page = 1; page <= whole.Length; page++)
                Assert.Equal(whole[page - 1], Id(Assert.Single(await ItemsAsync(client, route + window, page, 1, whole.Length))));
            Assert.Empty(await ItemsAsync(client, route + window, whole.Length + 1, 1, whole.Length));
        }
        const string adjacent = "?from=2026-12-04T11:30:00Z&to=2026-12-04T13:00:00Z";
        Assert.Equal(Id(early), Id(Assert.Single(await ItemsAsync(admin, Staff + adjacent))));
    }

    [Fact]
    public async Task Agendas_RejectInvalidIntervalsAndPagesWithoutChangingResults()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var student = await app.LoginAsync(AccountRole.Student);
        await PayAsync(app, admin);
        await SaveAsync(app, admin, "Fuerza", "12:00", "13:00");
        foreach (var route in new[] { Staff, Student })
        {
            var client = route == Staff ? admin : student;
            var before = Assert.Single(await ItemsAsync(client, route + Window));
            foreach (var query in new[]
            {
                "", "?from=2026-12-04T12:00:00Z", "?to=2026-12-04T13:00:00Z", "?from=bad&to=2026-12-04T13:00:00Z",
                "?from=2026-12-04T12:00:00&to=2026-12-04T13:00:00Z",
                "?from=2026-12-04T09:00:00-03:00&to=2026-12-04T12:00:00Z",
                "?from=2026-12-04T12:00:00Z&to=2026-12-04T11:59:59Z",
                "?from=2026-12-04T12:00:00Z&to=2027-01-04T12:00:00.0000001Z",
                Window + "&page=0", Window + "&page=100001", Window + "&pageSize=0", Window + "&pageSize=101"
            })
            {
                using var invalid = await client.GetAsync(route + query);
                await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, Invalid);
                Assert.Equal(before.GetRawText(), Assert.Single(await ItemsAsync(client, route + Window)).GetRawText());
            }
            using var malformed = await client.GetAsync(route + Window + "&page=internal-not-a-number");
            await AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "La solicitud contiene datos no válidos.");
            Assert.DoesNotContain("internal-not-a-number", await malformed.Content.ReadAsStringAsync());
            Assert.Equal(before.GetRawText(), Assert.Single(await ItemsAsync(client, route + Window)).GetRawText());
            const string maxRange = "?from=2026-12-04T12:00:00Z&to=2027-01-04T13:00:00%2B01:00";
            Assert.Equal(Id(before), Id(Assert.Single(await ItemsAsync(client, route + maxRange, 1, 100, 1))));
            Assert.Empty(await ItemsAsync(client, route + Window, 100000, 100, 1));
        }
    }

    private static async Task PayAsync(PaymentHttpApp app, HttpClient admin)
    {
        using var response = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static object Settings(string name, string start, string end, string? room = null, int capacity = 12) => new
    {
        name, startsAt = $"2026-12-04T{start}:00Z", endsAt = $"2026-12-04T{end}:00Z", trainerAccountId = "Trainer", capacity, room
    };

    private static async Task<JsonElement> SaveAsync(PaymentHttpApp app, HttpClient admin, string name, string start, string end, string? room = null, int capacity = 12)
    {
        using var response = await app.PostAsync(admin, Staff, Settings(name, start, end, room, capacity));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpResponseMessage> ChangeAsync(HttpClient admin, HttpMethod method, string path, JsonElement receipt, object? body)
    {
        var csrf = await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        request.Headers.Add("X-Class-Revision", receipt.GetProperty("revision").GetGuid().ToString("N"));
        return await admin.SendAsync(request);
    }

    private static async Task AddForeignMembershipsAsync(PaymentHttpApp app)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.AddRange(
            new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true },
            new GymMembership { AccountId = "Trainer", GymId = 2, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
    }

    private static Guid Id(JsonElement value) => value.GetProperty("id").GetGuid();

    private static async Task<JsonElement[]> ItemsAsync(HttpClient client, string path, int page = 1, int pageSize = 50, int? total = null)
    {
        if (page != 1 || pageSize != 50) path += $"&page={page}&pageSize={pageSize}";
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("X-Class-Revision"));
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "items", "page", "pageSize", "totalCount" }, data.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(page, data.GetProperty("page").GetInt32());
        Assert.Equal(pageSize, data.GetProperty("pageSize").GetInt32());
        var items = data.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(total ?? items.Length, data.GetProperty("totalCount").GetInt32());
        return items;
    }

    private static async Task AssertEmptyErrorAsync(HttpClient client, string route, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(route + Window);
        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("X-Class-Revision"));
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("X-Class-Revision"));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.Equal(title, problem.GetProperty("title").GetString());
        Assert.False(problem.TryGetProperty("detail", out _));
    }
}
