using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Accounts;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task AccountSessions_RevokeOnlyTheSelectedOwnedSession()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        const string password = "CorrectPassword1!";
        const string owner = "sessions@example.invalid";
        const string other = "other-sessions@example.invalid";
        await app.CreateAccountAsync(gym, owner, password, true, AccountRole.Trainer);
        await app.CreateAccountAsync(gym, other, password, true, AccountRole.Trainer);
        using var current = app.Client();
        using var remote = app.Client();
        using var outsider = app.Client();
        foreach (var (client, email) in new[] { (current, owner), (remote, owner), (outsider, other) })
        {
            using var login = await app.LoginAsync(client, gym, email, password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        const string path = "/api/account/sessions";
        var localRows = (await current.GetFromJsonAsync<AccountSessionResponse[]>(path))!;
        var currentId = Assert.Single(localRows, row => row.IsCurrent).Id;
        var remoteId = Assert.Single(localRows, row => !row.IsCurrent).Id;
        var foreignId = Assert.Single((await outsider.GetFromJsonAsync<AccountSessionResponse[]>(path))!).Id;
        Assert.Equal(remoteId, Assert.Single((await remote.GetFromJsonAsync<AccountSessionResponse[]>(path))!, row => row.IsCurrent).Id);

        using var selection = await app.PostAsync(current, "/api/account/memberships/select", new { gymId = gym });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        Assert.Equal(currentId, Assert.Single((await current.GetFromJsonAsync<AccountSessionResponse[]>(path))!, row => row.IsCurrent).Id);

        using var missingCsrf = await current.DeleteAsync($"{path}/{remoteId}");
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var stillActive = await remote.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);

        async Task<HttpResponseMessage> RevokeAsync(Guid id)
        {
            var csrf = await current.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"{path}/{id}");
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
            return await current.SendAsync(request);
        }

        using var foreignAttempt = await RevokeAsync(foreignId);
        Assert.Equal(HttpStatusCode.NotFound, foreignAttempt.StatusCode);
        using var revoked = await RevokeAsync(remoteId);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        using var denied = await remote.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Equal(currentId, Assert.Single((await current.GetFromJsonAsync<AccountSessionResponse[]>(path))!).Id);
        using var unaffected = await outsider.GetAsync("/api/account/me");
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }
}
