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
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("displayName").ValueKind);
        using var missingCsrf = await client.PutAsJsonAsync(path, new { displayName = "Not saved" });
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);

        async Task<HttpResponseMessage> UpdateAsync(object body)
        {
            var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
            return await client.SendAsync(request);
        }

        using var saved = await UpdateAsync(new { displayName = "  Julia Pérez  " });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True(saved.Headers.CacheControl?.NoStore);
        Assert.Equal("Julia Pérez", (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("displayName").GetString());
        using var invalid = await UpdateAsync(new { displayName = new string('A', 101) });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var selection = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = otherGym });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        Assert.Equal("Julia Pérez", (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("displayName").GetString());
        using var otherLogin = await app.LoginAsync(other, null, "other@example.invalid", password);
        Assert.Equal(HttpStatusCode.OK, otherLogin.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await other.GetFromJsonAsync<JsonElement>(path)).GetProperty("displayName").ValueKind);
        using var cleared = await UpdateAsync(new { displayName = (string?)null });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("displayName").ValueKind);
    }
}
