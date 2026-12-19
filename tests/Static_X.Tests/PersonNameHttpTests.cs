using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    private static async Task<HttpResponseMessage> CsrfJsonAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    private static async Task<(string First, string Last, string? Stamp, string? Hash, string? Email)> ReadPersonAsync(TestApp app, string id)
    {
        using var scope = app.Factory.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id);
        return (user.FirstName, user.LastName, user.SecurityStamp, user.PasswordHash, user.Email);
    }

    [Fact]
    public async Task TrainerName_GymAdminSetsTrimmedNamesWithoutTouchingCredentialsOrMembership()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        await SeedTrainerAsync(app, gym, "named", true, true);
        var before = await ReadPersonAsync(app, "named");
        using var scope = app.Factory.Services.CreateScope();
        var revision = (await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.AsNoTracking()
            .SingleAsync(m => m.AccountId == "named")).Revision;

        using var missingCsrf = await actor.PatchAsJsonAsync("/api/trainers/named/name", new { firstName = "Ana", lastName = "Gómez" });
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var saved = await CsrfJsonAsync(actor, HttpMethod.Patch, "/api/trainers/named/name", new { firstName = "  Ana ", lastName = " Gómez  " });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True(saved.Headers.CacheControl?.NoStore);
        var body = await saved.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Ana", "Gómez"), (body.GetProperty("firstName").GetString(), body.GetProperty("lastName").GetString()));
        var after = await ReadPersonAsync(app, "named");
        Assert.Equal(("Ana", "Gómez"), (after.First, after.Last));
        Assert.Equal((before.Stamp, before.Hash, before.Email), (after.Stamp, after.Hash, after.Email));
        using var check = app.Factory.Services.CreateScope();
        Assert.Equal(revision, (await check.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.AsNoTracking()
            .SingleAsync(m => m.AccountId == "named")).Revision);
        var row = (await actor.GetFromJsonAsync<JsonElement>("/api/trainers")).GetProperty("items").EnumerateArray().Single();
        Assert.Equal("Ana", row.GetProperty("firstName").GetString());
    }

    [Theory]
    [InlineData("", "Gómez")]
    [InlineData("Ana", "   ")]
    [InlineData(null, "Gómez")]
    [InlineData("Ana\u0007", "Gómez")]
    public async Task TrainerName_RejectsInvalidNames(string? firstName, string lastName)
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        await SeedTrainerAsync(app, gym, "named", true, true);
        using var response = await CsrfJsonAsync(actor, HttpMethod.Patch, "/api/trainers/named/name", new { firstName, lastName });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var tooLong = await CsrfJsonAsync(actor, HttpMethod.Patch, "/api/trainers/named/name", new { firstName = new string('A', 101), lastName });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal((string.Empty, string.Empty), ((await ReadPersonAsync(app, "named")).First, (await ReadPersonAsync(app, "named")).Last));
    }

    [Fact]
    public async Task TrainerName_RejectsWrongRoleOtherGymAndSharedPerson()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var other = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        await SeedTrainerAsync(app, other, "foreign", true, true);
        await SeedTrainerAsync(app, gym, "shared", true, true);
        await SeedTrainerAsync(app, gym, "coach", true, true);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = "shared", GymId = other, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
            await db.SaveChangesAsync();
        }
        var body = new { firstName = "Ana", lastName = "Gómez" };
        using var foreign = await CsrfJsonAsync(actor, HttpMethod.Patch, "/api/trainers/foreign/name", body);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var shared = await CsrfJsonAsync(actor, HttpMethod.Patch, "/api/trainers/shared/name", body);
        Assert.Equal(HttpStatusCode.Conflict, shared.StatusCode);
        var problem = await shared.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("person_shared", problem.GetProperty("code").GetString());
        Assert.StartsWith("La persona pertenece a otro gimnasio", problem.GetProperty("title").GetString());
        Assert.Equal(string.Empty, (await ReadPersonAsync(app, "shared")).First);
        Assert.Equal(string.Empty, (await ReadPersonAsync(app, "foreign")).First);

        using var trainer = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(trainer, gym, "coach@example.invalid", "CorrectPassword1!")).StatusCode);
        using var forbidden = await CsrfJsonAsync(trainer, HttpMethod.Patch, "/api/trainers/coach/name", body);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(string.Empty, (await ReadPersonAsync(app, "coach")).First);
    }

    [Fact]
    public async Task PersonalName_SelfEditPersistsOnlyNamesAndIsReturnedByProfile()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(gym, "self@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var client = app.Client();
        using var anonymous = await app.Client().PutAsJsonAsync("/api/account/profile/name", new { firstName = "Ana", lastName = "Gómez" });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, "self@example.invalid", "CorrectPassword1!")).StatusCode);
        var before = await ReadPersonAsync(app, account.Id);
        using var invalid = await CsrfJsonAsync(client, HttpMethod.Put, "/api/account/profile/name", new { firstName = "Ana", lastName = "" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var saved = await CsrfJsonAsync(client, HttpMethod.Put, "/api/account/profile/name", new { firstName = " Ana ", lastName = "Gómez" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var profile = await client.GetFromJsonAsync<JsonElement>("/api/account/profile");
        Assert.Equal(("Ana", "Gómez"), (profile.GetProperty("firstName").GetString(), profile.GetProperty("lastName").GetString()));
        var after = await ReadPersonAsync(app, account.Id);
        Assert.Equal((before.Stamp, before.Hash, before.Email), (after.Stamp, after.Hash, after.Email));
    }
}
