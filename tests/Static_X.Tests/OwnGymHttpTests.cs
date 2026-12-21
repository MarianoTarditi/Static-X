using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Accounts;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

/// <summary>Verifies that an existing gym administrator creates its own pending gym through the CSRF-protected endpoint.</summary>
public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task CreateOwnGym_GymAdministrator_RequiresCsrfAndCreatesPendingGymListedAsUnavailable()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var live = await app.CreateGymAsync();
        await app.CreateAccountAsync(live, "owner@example.com", "OwnerPassword1!", true, AccountRole.GymAdmin);
        await app.CreateAccountAsync(live, "coach@example.com", "CoachPassword1!", true, AccountRole.Trainer);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "owner@example.com", "OwnerPassword1!")).StatusCode);
        using (var missingCsrf = await client.PostAsJsonAsync("/api/account/gyms", new { key = "k1", gymName = "Sede Norte" }))
            Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var created = await app.PostAsync(client, "/api/account/gyms", new { key = "k1", gymName = "Sede Norte" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var gymId = await created.Content.ReadFromJsonAsync<int>();
        using (var replay = await app.PostAsync(client, "/api/account/gyms", new { key = "k1", gymName = "Sede Norte" }))
            Assert.Equal(gymId, await replay.Content.ReadFromJsonAsync<int>());
        var unavailable = (await client.GetFromJsonAsync<UnavailableMembershipResponse[]>("/api/account/memberships/unavailable"))!;
        Assert.Contains(unavailable, m => m.GymId == gymId && m.Status == "PendingActivation" && m.Role == AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.False((await db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == gymId)).IsEnabled);
        }

        using var coach = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(coach, null, "coach@example.com", "CoachPassword1!")).StatusCode);
        using var refused = await app.PostAsync(coach, "/api/account/gyms", new { key = "k2", gymName = "Mío" });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }
}
