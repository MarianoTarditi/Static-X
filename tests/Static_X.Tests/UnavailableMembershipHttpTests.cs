using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Accounts;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

/// <summary>Verifies the read-only listing of accepted memberships in gyms that are pending activation or suspended.</summary>
public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task UnavailableMemberships_ClassifyPendingAndSuspended_ExcludeDeletedAndLiveAndOthers()
    {
        await using var app = await TestApp.CreateAsync();
        var live = await app.CreateGymAsync();
        var pending = await app.CreateGymAsync();
        var suspended = await app.CreateGymAsync();
        var deleted = await app.CreateGymAsync();
        var foreign = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(pending, "owner@example.com", "OwnerPassword1!", true, AccountRole.GymAdmin);
        await app.CreateAccountAsync(foreign, "other@example.com", "OtherPassword1!", true, AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            foreach (var gym in new[] { live, suspended, deleted })
            {
                db.GymMemberships.Add(new GymMembership
                {
                    AccountId = person.Id, GymId = gym, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true,
                    Revision = Guid.NewGuid(),
                });
            }
            db.Set<GymSubscription>().Add(new GymSubscription { GymId = pending, MonthlyPriceCents = 100 });
            db.Set<GymSubscription>().Add(new GymSubscription { GymId = suspended, MonthlyPriceCents = 100, StartedAtUtc = DateTime.UtcNow.AddMonths(-2), SuspendedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await db.Gimnasios.Where(g => g.Id == pending || g.Id == suspended || g.Id == deleted || g.Id == foreign)
                .ExecuteUpdateAsync(s => s.SetProperty(g => g.IsEnabled, false));
            await db.Gimnasios.Where(g => g.Id == deleted).ExecuteUpdateAsync(s => s.SetProperty(g => g.DeletedAt, DateTimeOffset.UtcNow));
        }

        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "owner@example.com", "OwnerPassword1!")).StatusCode);
        var selectable = (await client.GetFromJsonAsync<MembershipResponse[]>("/api/account/memberships"))!;
        Assert.Equal([live], selectable.Select(m => m.GymId));
        var unavailable = (await client.GetFromJsonAsync<UnavailableMembershipResponse[]>("/api/account/memberships/unavailable"))!;
        Assert.Equal(2, unavailable.Length);
        Assert.Contains(unavailable, m => m.GymId == pending && m.Status == "PendingActivation" && m.Role == AccountRole.GymAdmin);
        Assert.Contains(unavailable, m => m.GymId == suspended && m.Status == "Suspended" && m.Role == AccountRole.Trainer);
        Assert.DoesNotContain(unavailable, m => m.GymId == deleted || m.GymId == foreign || m.GymId == live);
        using var select = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = pending });
        Assert.NotEqual(HttpStatusCode.OK, select.StatusCode);

        using var otherClient = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(otherClient, null, "other@example.com", "OtherPassword1!")).StatusCode);
        var otherList = (await otherClient.GetFromJsonAsync<UnavailableMembershipResponse[]>("/api/account/memberships/unavailable"))!;
        Assert.Equal(foreign, Assert.Single(otherList).GymId);
        Assert.Equal("PendingActivation", otherList[0].Status);
    }

    [Fact]
    public async Task UnavailableMemberships_ForPlatformAdministrator_IsEmpty()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var tenant = await app.CreateAccountAsync(gym, "owner@example.com", "OwnerPassword1!", true, AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Gimnasios.Where(g => g.Id == gym).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsEnabled, false));
        }
        await PromoteToPlatformAsync(app, tenant.Id);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "owner@example.com", "OwnerPassword1!")).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<UnavailableMembershipResponse[]>("/api/account/memberships/unavailable"))!);
    }

    [Fact]
    public async Task UnavailableMemberships_Anonymous_IsRejected()
    {
        await using var app = await TestApp.CreateAsync();
        using var client = app.Client();
        var response = await client.GetAsync("/api/account/memberships/unavailable");
        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }
}
