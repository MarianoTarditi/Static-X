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
        var publication = new { expectedRevision = (Guid?)null, days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };

        // Without any assignment the trainer already sees and coaches the whole gym roster.
        var roster = (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32();
        Assert.True(roster > 0);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync(ficha + "/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, await PutJsonAsync(trainer, ficha + "/routine", publication));
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync(ficha + "/routine")).StatusCode);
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
        foreach (var path in new[] { ficha, ficha + "/profile", ficha + "/routine" })
        {
            using var allowed = await trainer.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }
        Assert.Equal(roster, (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32());
        var current = (await trainer.GetFromJsonAsync<JsonElement>(ficha + "/routine")).GetProperty("routine").GetProperty("revision").GetGuid();
        Assert.Equal(HttpStatusCode.OK, await PutJsonAsync(trainer, ficha + "/routine", new { expectedRevision = (Guid?)current, publication.days }));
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
        var publication = new { expectedRevision = (Guid?)null, days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };
        Assert.Equal(HttpStatusCode.Created, await PutJsonAsync(trainer, "/api/students/1/routine", publication));
        var routine = (await student.GetFromJsonAsync<JsonElement>("/api/student/me/routine")).GetProperty("routine");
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
