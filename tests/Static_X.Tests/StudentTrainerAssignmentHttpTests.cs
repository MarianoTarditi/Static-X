using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentTrainerAssignmentHttpTests
{
    private const string Assignment = "/api/students/1/trainer";

    [Fact]
    public async Task CoachingAccess_IgnoresOptionalAssignmentForEveryGymTrainer()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string ficha = "/api/students/1";
        var publication = new { name = "Rutina", days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };

        // Without any assignment the trainer already sees and coaches the whole gym roster.
        var roster = (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32();
        Assert.True(roster > 0);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync(ficha + "/profile")).StatusCode);
        using var created = await app.PostAsync(trainer, ficha + "/routines", publication);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var routineId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync($"{ficha}/routines/{routineId}")).StatusCode);
        using var payment = await app.PostAsync(trainer, "/api/payments/students/1", await app.ConfirmationAsync(trainer));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await PutJsonAsync(trainer, ficha, new { nombre = "Ana", apellido = "Pérez", email = "ana@example.invalid" }));

        // Assigning the ficha to another trainer is informational only and keeps access unchanged.
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { Id = "NewCoach", Email = "newcoach@example.invalid", NormalizedEmail = "NEWCOACH@EXAMPLE.INVALID", EmailConfirmed = true });
        db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "NewCoach", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "NewCoach"));
        Assert.Equal("NewCoach", (await admin.GetFromJsonAsync<JsonElement>(Assignment)).GetProperty("trainerAccountId").GetString());
        foreach (var path in new[] { ficha, ficha + "/profile", $"{ficha}/routines/{routineId}" })
        {
            using var allowed = await trainer.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }
        Assert.Equal(roster, (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32());
        var current = (await trainer.GetFromJsonAsync<JsonElement>($"{ficha}/routines/{routineId}")).GetProperty("revision").GetGuid();
        Assert.Equal(HttpStatusCode.OK, await PutJsonAsync(trainer, $"{ficha}/routines/{routineId}", new { name = "Rutina", expectedRevision = (Guid?)current, publication.days }));
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Delete, Assignment, null));
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync(ficha + "/profile")).StatusCode);
    }

    [Fact]
    public async Task StudentWithoutTrainer_ReadsRoutinePaysAndChecksIn()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using (var scope = app.Factory.Services.CreateScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Set<StudentTrainerAssignment>().AnyAsync());

        using var payment = await app.PostAsync(admin, "/api/payments/students/1", await app.ConfirmationAsync(admin));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        var publication = new { name = "Rutina", days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };
        using var created = await app.PostAsync(trainer, "/api/students/1/routines", publication);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var routineId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(routineId, Assert.Single((await student.GetFromJsonAsync<JsonElement>("/api/student/me/routines")).GetProperty("routines").EnumerateArray()).GetProperty("id").GetInt32());
        var routine = await student.GetFromJsonAsync<JsonElement>($"/api/student/me/routines/{routineId}");
        Assert.Equal("Squat", routine.GetProperty("days")[0].GetProperty("exercises")[0].GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/student/me/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync("/api/student/me/coverage")).StatusCode);

        using var attempt = await app.PostAsync(trainer, "/api/reception/students/1/attempts", null);
        Assert.True((await attempt.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("admitted").GetBoolean());
    }

    private static async Task<HttpStatusCode> PutJsonAsync(HttpClient client, string path, object body)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Fact]
    public async Task Administrator_CanAssignReplaceAndClearTrainer()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { Id = "SecondTrainer", Email = "second@example.invalid", NormalizedEmail = "SECOND@EXAMPLE.INVALID", EmailConfirmed = true });
        db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "SecondTrainer", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();

        Assert.Equal(JsonValueKind.Null, (await ReadAsync(admin)).ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "Trainer"));
        Assert.Equal("Trainer", (await ReadAsync(admin)).GetString());
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "SecondTrainer"));
        Assert.Equal("SecondTrainer", (await ReadAsync(admin)).GetString());
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Delete, Assignment));
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Delete, Assignment));
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(admin)).ValueKind);
    }

    [Fact]
    public async Task Assignment_RejectsOtherGymsIneligibleTrainersAndUnauthorizedWrites()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { Id = "ForeignTrainer", Email = "foreign@example.invalid", NormalizedEmail = "FOREIGN@EXAMPLE.INVALID", EmailConfirmed = true });
        db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "ForeignTrainer", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();

        Assert.Equal(HttpStatusCode.Forbidden, await WriteAsync(trainer, HttpMethod.Put, Assignment, "Trainer"));
        using var missingCsrf = await admin.PutAsJsonAsync(Assignment, new { trainerAccountId = "Trainer" });
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, await WriteAsync(admin, HttpMethod.Put, Assignment, "ForeignTrainer"));
        Assert.Equal(HttpStatusCode.NotFound, await WriteAsync(admin, HttpMethod.Put, Assignment, "Student"));
        Assert.Equal(HttpStatusCode.NotFound, await WriteAsync(admin, HttpMethod.Put, "/api/students/2/trainer", "Trainer"));
        var trainerMembership = await db.GymMemberships.FindAsync("Trainer", 1);
        Assert.NotNull(trainerMembership);
        trainerMembership.IsBlocked = true;
        trainerMembership.IsEnabled = false;
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, await WriteAsync(admin, HttpMethod.Put, Assignment, "Trainer"));
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(admin)).ValueKind);
    }

    [Fact]
    public async Task RosterTrainerFilter_ListsOnlySameGymAssignmentsAndMatchesTrainerCount()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            // A foreign-gym assignment must never leak into gym 1, even when its trainer id is requested there.
            db.Users.Add(new IdentityAccount { Id = "ForeignTrainer", Email = "foreign@example.invalid", NormalizedEmail = "FOREIGN@EXAMPLE.INVALID", EmailConfirmed = true });
            db.GymMemberships.Add(new GymMembership { GymId = 2, AccountId = "ForeignTrainer", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
            db.Set<StudentTrainerAssignment>().Add(new StudentTrainerAssignment { GymId = 2, StudentId = 2, TrainerAccountId = "ForeignTrainer" });
            await db.SaveChangesAsync();
        }
        Assert.Equal(0, await TrainerRosterCountAsync(admin, "ForeignTrainer"));
        Assert.Equal(0, await TrainerRosterCountAsync(admin, "Trainer"));
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "Trainer"));

        var filtered = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?trainer=Trainer");
        var item = Assert.Single(filtered.GetProperty("items").EnumerateArray());
        Assert.Equal(1, item.GetProperty("id").GetInt32());
        var trainers = await admin.GetFromJsonAsync<JsonElement>("/api/trainers");
        var count = trainers.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("accountId").GetString() == "Trainer")
            .GetProperty("assignedStudentCount").GetInt32();
        Assert.Equal(count, filtered.GetProperty("totalCount").GetInt32());
        Assert.Equal(0, await TrainerRosterCountAsync(admin, "Unknown"));
        Assert.True((await admin.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32() >= count);

        foreach (var invalid in new[] { "/api/students/roster?trainer=", "/api/students/roster?trainer=%20",
            "/api/students/roster?trainer=a&trainer=b", "/api/students/roster?trainer=" + new string('x', 451) })
        {
            using var response = await admin.GetAsync(invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using var forbidden = await trainer.GetAsync("/api/students/roster?trainer=Trainer");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Roster_ProjectsTrainerNameAndFiltersByRoutinePresence()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Users.Add(new IdentityAccount { Id = "OtherCoach", FirstName = "Laura", LastName = "Gómez", Email = "laura@example.invalid", NormalizedEmail = "LAURA@EXAMPLE.INVALID", EmailConfirmed = true });
            db.Users.Add(new IdentityAccount { Id = "NamelessCoach", Email = "nameless@example.invalid", NormalizedEmail = "NAMELESS@EXAMPLE.INVALID", EmailConfirmed = true });
            db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "OtherCoach", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "NamelessCoach", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "OtherCoach"));

        // Another trainer's assignment is resolvable by name for a trainer, without any trainer-list call.
        foreach (var client in new[] { trainer, admin })
        {
            var row = await RosterRowAsync(client, 1);
            Assert.Equal("OtherCoach", row.GetProperty("trainerAccountId").GetString());
            Assert.Equal("Laura Gómez", row.GetProperty("trainerName").GetString());
        }
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "NamelessCoach"));
        Assert.Equal("nameless@example.invalid", (await RosterRowAsync(trainer, 1)).GetProperty("trainerName").GetString());
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Delete, Assignment, null));
        Assert.Equal(JsonValueKind.Null, (await RosterRowAsync(trainer, 1)).GetProperty("trainerName").ValueKind);

        // Routine presence filter: "none" and "any" partition the roster and agree with the row flag.
        var total = (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster?pageSize=100")).GetProperty("totalCount").GetInt32();
        Assert.False((await RosterRowAsync(trainer, 1)).GetProperty("hasRoutine").GetBoolean());
        var publication = new { name = "Rutina", days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };
        using (var created = await app.PostAsync(trainer, "/api/students/1/routines", publication))
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True((await RosterRowAsync(trainer, 1)).GetProperty("hasRoutine").GetBoolean());
        foreach (var client in new[] { trainer, admin })
        {
            var none = await client.GetFromJsonAsync<JsonElement>("/api/students/roster?routine=none&pageSize=100");
            var any = await client.GetFromJsonAsync<JsonElement>("/api/students/roster?routine=any&pageSize=100");
            Assert.Equal(total, none.GetProperty("totalCount").GetInt32() + any.GetProperty("totalCount").GetInt32());
            Assert.All(none.GetProperty("items").EnumerateArray(), row => Assert.False(row.GetProperty("hasRoutine").GetBoolean()));
            Assert.DoesNotContain(none.GetProperty("items").EnumerateArray(), row => row.GetProperty("id").GetInt32() == 1);
            var withRoutine = Assert.Single(any.GetProperty("items").EnumerateArray());
            Assert.Equal(1, withRoutine.GetProperty("id").GetInt32());
        }
        foreach (var invalid in new[] { "routine=", "routine=all", "routine=None", "routine=none&routine=any", "routine=none,any" })
        {
            using var response = await trainer.GetAsync("/api/students/roster?" + invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    private static async Task<JsonElement> RosterRowAsync(HttpClient client, int studentId) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/students/roster?pageSize=100")).GetProperty("items").EnumerateArray()
            .Single(row => row.GetProperty("id").GetInt32() == studentId);

    private static async Task<int> TrainerRosterCountAsync(HttpClient client, string trainerId) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/students/roster?trainer=" + Uri.EscapeDataString(trainerId))).GetProperty("totalCount").GetInt32();

    private static async Task<JsonElement> ReadAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>(Assignment)).GetProperty("trainerAccountId");

    private static async Task<HttpStatusCode> WriteAsync(HttpClient client, HttpMethod method, string path, string? trainerAccountId = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(method, path);
        if (trainerAccountId is not null) request.Content = JsonContent.Create(new { trainerAccountId });
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
