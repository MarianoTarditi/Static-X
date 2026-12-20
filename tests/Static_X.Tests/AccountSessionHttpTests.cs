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

    [Fact]
    public async Task AccountSessions_ListOnlyLiveSessionsAndReplaceTheBrowserSessionOnRelogin()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        const string password = "CorrectPassword1!";
        const string owner = "relogin@example.invalid";
        await app.CreateAccountAsync(gym, owner, password, true, AccountRole.Trainer);
        using var browser = app.Client();
        using var other = app.Client();
        foreach (var client in new[] { browser, browser, other })
        {
            using var login = await app.LoginAsync(client, gym, owner, password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        const string path = "/api/account/sessions";
        var rows = (await browser.GetFromJsonAsync<AccountSessionResponse[]>(path))!;
        Assert.Equal(2, rows.Length);
        Assert.Single(rows, row => row.IsCurrent);
        Assert.All(rows, row => Assert.True(row.ExpiresAt > DateTimeOffset.UtcNow));

        var csrf = await browser.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{path}/{Assert.Single(rows, row => !row.IsCurrent).Id}");
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var revoked = await browser.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.True(Assert.Single((await browser.GetFromJsonAsync<AccountSessionResponse[]>(path))!).IsCurrent);
    }

    [Fact]
    public async Task AccountSessions_RevokeOthersKeepsOnlyTheCallerAndRequiresCsrf()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        const string password = "CorrectPassword1!";
        const string owner = "revoke-others@example.invalid";
        await app.CreateAccountAsync(gym, owner, password, true, AccountRole.Trainer);
        using var current = app.Client();
        using var second = app.Client();
        using var third = app.Client();
        foreach (var client in new[] { current, second, third })
        {
            using var login = await app.LoginAsync(client, gym, owner, password);
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        const string path = "/api/account/sessions/revoke-others";
        using var missingCsrf = await current.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var revoked = await app.PostAsync(current, path, new { });
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.True(Assert.Single((await current.GetFromJsonAsync<AccountSessionResponse[]>("/api/account/sessions"))!).IsCurrent);
        foreach (var client in new[] { second, third })
        {
            using var denied = await client.GetAsync("/api/account/me");
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36", "Chrome · Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0 Safari/537.36 Edg/131.0", "Edge · Windows")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 Version/17.0 Mobile Safari/604.1", "Safari · iPhone")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0", "Firefox · Linux")]
    [InlineData("curl/8.4.0", null)]
    [InlineData(null, null)]
    public void DeviceLabel_ParsesBrowserAndSystem(string? userAgent, string? expected) =>
        Assert.Equal(expected, global::DAL.Repositories.Implementation.DeviceLabelParser.Parse(userAgent));
}
