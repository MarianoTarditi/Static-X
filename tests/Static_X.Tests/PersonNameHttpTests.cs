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
