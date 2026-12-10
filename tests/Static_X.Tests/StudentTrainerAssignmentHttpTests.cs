using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentTrainerAssignmentHttpTests
{
    private const string Assignment = "/api/students/1/trainer";

    [Fact]
    public async Task CoachingAccess_FollowsReassignmentWhilePaymentRegistrationRemainsAvailable()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        const string ficha = "/api/students/1";
        var publication = new { expectedRevision = (Guid?)null, days = new[] { new { exercises = new[] { new { name = "Squat", sets = 3, repetitions = 10, restSeconds = 60 } } } } };

        Assert.Equal(0, (await trainer.GetFromJsonAsync<JsonElement>("/api/students")).GetProperty("totalCount").GetInt32());
        using var unassigned = await trainer.GetAsync(ficha + "/routine");
        Assert.Equal(HttpStatusCode.NotFound, unassigned.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "Trainer"));
        using var payment = await app.PostAsync(trainer, "/api/payments/students/1", await app.ConfirmationAsync(trainer));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        Assert.Equal(1, (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32());
        var profile = await trainer.GetFromJsonAsync<JsonElement>(ficha + "/profile");
        var row = profile.GetProperty("student");
        Assert.Equal("Current", row.GetProperty("paymentStatus").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("lastPaidOn").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("lastPaymentMethod").ValueKind);
        Assert.Equal(HttpStatusCode.Created, await PutJsonAsync(trainer, ficha + "/routine", publication));
        Assert.Equal(HttpStatusCode.Forbidden, await PutJsonAsync(trainer, ficha, new { nombre = "Ana", apellido = "Pérez", email = "ana@example.invalid" }));

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { Id = "NewCoach", Email = "newcoach@example.invalid", NormalizedEmail = "NEWCOACH@EXAMPLE.INVALID", EmailConfirmed = true });
        db.GymMemberships.Add(new GymMembership { GymId = 1, AccountId = "NewCoach", Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync(admin, HttpMethod.Put, Assignment, "NewCoach"));
        foreach (var path in new[] { ficha, ficha + "/profile", ficha + "/routine" })
        {
            using var denied = await trainer.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        }
        Assert.Equal(0, (await trainer.GetFromJsonAsync<JsonElement>("/api/students/roster")).GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, await PutJsonAsync(trainer, ficha + "/routine", publication));
        using var renewed = await app.PostAsync(trainer, "/api/payments/students/1", await app.ConfirmationAsync(trainer));
        Assert.Equal(HttpStatusCode.Created, renewed.StatusCode);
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
