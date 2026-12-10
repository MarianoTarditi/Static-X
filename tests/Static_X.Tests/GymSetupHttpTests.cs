using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSetupHttpTests
{
    private const string Setup = "/api/gym/settings/setup";

    [Fact]
    public async Task Setup_ResumesAcrossSessionsAndRetainsCompletion()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var initial = await admin.GetFromJsonAsync<JsonElement>(Setup);
        Assert.Equal("Profile", initial.GetProperty("step").GetString());
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("updatedAt").ValueKind);

        using var blocked = await admin.PutAsJsonAsync(Setup, new { step = "Plans" });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        using var invalid = await SaveAsync(admin, "Unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var saved = await SaveAsync(admin, "Plans");
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.True(saved.Headers.CacheControl?.NoStore);

        using var nextSession = await app.LoginAsync(AccountRole.GymAdmin);
        var resumed = await nextSession.GetFromJsonAsync<JsonElement>(Setup);
        Assert.Equal("Plans", resumed.GetProperty("step").GetString());
        Assert.Equal(app.Clock.Now, resumed.GetProperty("updatedAt").GetDateTimeOffset());
        using var done = await SaveAsync(nextSession, "Completed");
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        var completed = await done.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", completed.GetProperty("step").GetString());
        using var stale = await SaveAsync(admin, "Payments");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        Assert.True(JsonElement.DeepEquals(completed, await stale.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public async Task Setup_IsUnavailableToTrainersAndWhenTheGymIsDisabled()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var forbidden = await trainer.GetAsync(Setup);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        await db.Gimnasios.Where(gym => gym.Id == 1).ExecuteUpdateAsync(update => update.SetProperty(gym => gym.IsEnabled, false));
        using var unavailable = await admin.GetAsync(Setup);
        Assert.Contains(unavailable.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        Assert.False(await db.Set<GymSetupProgress>().AnyAsync());
    }

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient client, string step)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, Setup) { Content = JsonContent.Create(new { step }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
