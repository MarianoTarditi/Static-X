using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task PersonalProfile_PersistsAcrossMembershipSelectionAndRequiresCsrf()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        const string password = "CorrectPassword1!";
        var account = await app.CreateAccountAsync(gym, "profile@example.invalid", password, true, AccountRole.Student);
        await app.CreateAccountAsync(otherGym, "other@example.invalid", password, true, AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.Add(new GymMembership { GymId = otherGym, AccountId = account.Id, Role = AccountRole.Student, IsEnabled = true, IsAccepted = true });
        await db.SaveChangesAsync();

        const string path = "/api/account/profile";
        using var client = app.Client();
        using var other = app.Client();
        using var anonymous = await other.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var login = await app.LoginAsync(client, null, "profile@example.invalid", password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("gymId").ValueKind);
        var profile = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.False(profile.TryGetProperty("displayName", out _));
        using var removed = await client.PutAsJsonAsync(path, new { displayName = "Not saved" });
        Assert.False(removed.IsSuccessStatusCode);

        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{path}/name") { Content = JsonContent.Create(new { firstName = " Julia ", lastName = "Pérez" }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var saved = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        using var selection = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = otherGym });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        var persisted = await client.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Julia", persisted.GetProperty("firstName").GetString());
        Assert.Equal("Pérez", persisted.GetProperty("lastName").GetString());
        using var otherLogin = await app.LoginAsync(other, null, "other@example.invalid", password);
        Assert.Equal(HttpStatusCode.OK, otherLogin.StatusCode);
        Assert.NotEqual("Julia", (await other.GetFromJsonAsync<JsonElement>(path)).GetProperty("firstName").GetString());
    }
}
