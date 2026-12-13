using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Gyms;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class TrialRequestHttpTests
{
    [Fact]
    public async Task TrialIntake_ValidatesAndDeduplicatesPublicSubmissionAndRestrictsListingToPlatform()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var visitor = app.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var platform = await app.LoginAsync(AccountRole.SuperAdmin);
        const string route = "/api/trial-requests";
        var key = Guid.NewGuid();
        var request = new { key, gymName = " Arena Norte ", whatsApp = "+54 9 11 5555-0100" };
        using var invalid = await app.PostAsync(visitor, route, new { key, gymName = "Arena Norte", whatsApp = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var submitted = await app.PostAsync(visitor, route, request);
        Assert.Equal(HttpStatusCode.NoContent, submitted.StatusCode);
        using var replay = await app.PostAsync(visitor, route, request);
        Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);
        using var conflict = await app.PostAsync(visitor, route, new { key, gymName = "Otro", whatsApp = request.whatsApp });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var denied = await admin.GetAsync(route);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var anonymous = await visitor.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var list = await platform.GetAsync(route + "?page=1&pageSize=1");
        list.EnsureSuccessStatusCode();
        Assert.True(list.Headers.CacheControl?.NoStore);
        var page = (await list.Content.ReadFromJsonAsync<GymTrialRequestPageResponse>())!;
        Assert.Equal(1, page.TotalCount);
        var item = Assert.Single(page.Items);
        Assert.Equal("Arena Norte", item.GymName);
        Assert.Equal("+5491155550100", item.WhatsApp);
        var beyond = (await platform.GetFromJsonAsync<GymTrialRequestPageResponse>(route + "?page=2&pageSize=1"))!;
        Assert.Equal(1, beyond.TotalCount);
        Assert.Empty(beyond.Items);
    }

    [Fact]
    public async Task TrialIntake_RequiresCsrfAndThrottlesAnonymousWrites()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var visitor = app.Factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        const string route = "/api/trial-requests";
        var request = new { key = Guid.NewGuid(), gymName = "Arena Norte", whatsApp = "+5491155550100" };
        using var noCsrf = await visitor.PostAsJsonAsync(route, request);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var accepted = await app.PostAsync(visitor, route, request);
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        }
        using var limited = await app.PostAsync(visitor, route, request);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
    }
}
