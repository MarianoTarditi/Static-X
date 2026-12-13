using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentHttpTests
{
    [Theory]
    [InlineData(AccountRole.GymAdmin)]
    public async Task StudentProfile_ReturnsExactInactiveFichaWithTheRosterProjection(AccountRole role)
    {
        var clock = new RosterClock(RosterNow);
        await using var app = await TestApp.CreateAsync(rosterClock: clock);
        var gym = await app.GymAsync();
        var otherGym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, role);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        RosterFicha(db, gym, "Ana", "Pérez");
        var ficha = RosterFicha(db, gym, "Ana", "Pérez", active: false);
        RosterFicha(db, otherGym, "Ana", "Pérez");
        var price = new GymPassPrice { GymId = gym, AmountCents = 1000, EffectiveFrom = RosterToday.AddDays(-100), CreatedAt = RosterNow, CreatedBy = "actor" };
        db.GymPassPrices.Add(price);
        await db.SaveChangesAsync();
        AddRosterPayment(db, ficha, price.Id, RosterToday.AddDays(9));
        AddRosterPayment(db, ficha, price.Id, RosterToday.AddDays(30), sequence: 2, isVoid: true);
        await db.SaveChangesAsync();

        var basicPath = $"/api/students/{ficha.Id}";
        var historyPath = $"/api/payments/students/{ficha.Id}?page=2&pageSize=1";
        var basicBefore = await client.GetStringAsync(basicPath);
        var historyBefore = await client.GetStringAsync(historyPath);
        foreach (var (date, status) in new[] { ("2026-11-15", "Current"), ("2026-11-16", "ExpiringSoon") })
        {
            using var response = await client.GetAsync($"{basicPath}/profile?gymId={otherGym}&id={int.MaxValue}&activo=true");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var profile = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(new[] { "businessDate", "planId", "planName", "registeredOn", "student", "trainerAccountId" }, profile.EnumerateObject().Select(property => property.Name).Order());
            Assert.Equal(date, profile.GetProperty("businessDate").GetString());
            foreach (var field in new[] { "planId", "planName", "registeredOn", "trainerAccountId" })
                Assert.Equal(JsonValueKind.Null, profile.GetProperty(field).ValueKind);

            var row = profile.GetProperty("student");
            Assert.Equal(ficha.Id, row.GetProperty("id").GetInt32());
            Assert.False(row.GetProperty("activo").GetBoolean());
            Assert.Equal(status, row.GetProperty("paymentStatus").GetString());
            Assert.Equal("2026-11-23", row.GetProperty("paidThrough").GetString());
            Assert.Equal("Transfer", row.GetProperty("lastPaymentMethod").GetString());
            Assert.Equal("NoAccount", row.GetProperty("appAccessState").GetString());
            var roster = await ReadRosterAsync(client, "?search=Ana&activo=false&pageSize=1");
            Assert.Equal(1, roster.GetProperty("totalCount").GetInt32());
            Assert.True(JsonElement.DeepEquals(Assert.Single(roster.GetProperty("items").EnumerateArray()), row));
            clock.UtcNow = RosterNow.AddSeconds(1);
        }

        Assert.Equal(basicBefore, await client.GetStringAsync(basicPath));
        Assert.Equal(historyBefore, await client.GetStringAsync(historyPath));
    }

    [Fact]
    public async Task StudentProfile_ShowsRecordedDetailsToAdminAndAssignedTrainer()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string profilePath = "/api/students/1/profile";
        using var unassigned = await trainer.GetAsync(profilePath);
        Assert.Equal(HttpStatusCode.NotFound, unassigned.StatusCode);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var plan = new GymPlan { GymId = 1, Name = "Monthly strength" };
        db.Add(new StudentGymPlan { GymId = 1, StudentId = 1, Plan = plan });
        db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 1, TrainerAccountId = "Trainer" });
        db.AddRange(
            new StudentMovement { GymId = 1, StudentId = 1, Kind = StudentMovementKind.Registration,
                OccurredAt = new DateTimeOffset(2026, 10, 6, 2, 0, 0, TimeSpan.Zero), BusinessDate = new DateOnly(2026, 10, 5) },
            new StudentMovement { GymId = 1, StudentId = 1, Kind = StudentMovementKind.Reactivation,
                OccurredAt = new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero), BusinessDate = new DateOnly(2026, 11, 1) });
        await db.SaveChangesAsync();

        foreach (var client in new[] { admin, trainer })
        {
            var profile = await client.GetFromJsonAsync<JsonElement>(profilePath);
            Assert.Equal("Trainer", profile.GetProperty("trainerAccountId").GetString());
            Assert.Equal(plan.Id, profile.GetProperty("planId").GetInt64());
            Assert.Equal("Monthly strength", profile.GetProperty("planName").GetString());
            Assert.Equal("2026-10-05", profile.GetProperty("registeredOn").GetString());
        }
    }

    [Fact]
    public async Task StudentProfile_RejectsNonpositiveIdsAndHidesForeignFichas()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        var otherGym = await app.GymAsync();
        using var client = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var other = await app.LoginAsync(otherGym, AccountRole.GymAdmin);
        using var own = await app.PostAsync(client, Valid());
        using var foreign = await app.PostAsync(other, Valid());
        Assert.Equal(HttpStatusCode.Created, own.StatusCode);
        Assert.Equal(HttpStatusCode.Created, foreign.StatusCode);
        var before = await client.GetStringAsync("/api/students");
        var foreignBefore = await other.GetStringAsync(foreign.Headers.Location);

        async Task<string> AssertProblem(string path, HttpStatusCode status, string title)
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(status, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var raw = await response.Content.ReadAsStringAsync();
            using var problem = JsonDocument.Parse(raw);
            Assert.Equal((int)status, problem.RootElement.GetProperty("status").GetInt32());
            Assert.Equal(title, problem.RootElement.GetProperty("title").GetString());
            return raw;
        }

        foreach (var id in new[] { 0, -1 })
            await AssertProblem($"/api/students/{id}/profile", HttpStatusCode.BadRequest, "Se requiere un identificador de alumno positivo.");
        var missing = await AssertProblem($"/api/students/{int.MaxValue}/profile", HttpStatusCode.NotFound, "No se encontró al alumno.");
        var cross = await AssertProblem($"{foreign.Headers.Location}/profile?gymId={otherGym}&gimnasioId={otherGym}", HttpStatusCode.NotFound, "No se encontró al alumno.");
        Assert.Equal(missing, cross);
        Assert.Equal(before, await client.GetStringAsync("/api/students"));
        Assert.Equal(foreignBefore, await other.GetStringAsync(foreign.Headers.Location));
    }

    [Fact]
    public async Task StudentProfile_RequiresLiveSelectedStaffAuthorization()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var authorized = await app.LoginAsync(gym, AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(gym, AccountRole.Trainer);
        using var student = await app.LoginAsync(gym, AccountRole.Student);
        using var anonymous = app.Client();
        using var created = await app.PostAsync(authorized, Valid());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var basicBefore = await authorized.GetStringAsync(created.Headers.Location);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = db.GymMemberships.Single(m => m.GymId == gym && m.Role == AccountRole.Trainer);
            membership.IsBlocked = true;
            membership.IsEnabled = false;
            membership.Revision = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        foreach (var (caller, status) in new[] { (anonymous, HttpStatusCode.Unauthorized), (student, HttpStatusCode.Forbidden), (trainer, HttpStatusCode.Unauthorized) })
        {
            using var response = await caller.GetAsync($"{created.Headers.Location}/profile");
            Assert.Equal(status, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
        Assert.Equal(basicBefore, await authorized.GetStringAsync(created.Headers.Location));
    }
}
