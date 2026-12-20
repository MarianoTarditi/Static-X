using System.Net;
using System.Net.Http.Json;
using BLL.DTOs.Accounts;
using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

/// <summary>Verifies that platform administrators never obtain or keep tenant authority.</summary>
public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task PlatformLogin_WithOneLiveMembership_StaysPersonOnlyAndCannotSelectIt()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var tenant = await app.CreateAccountAsync(gym, "owner@example.com", "OwnerPassword1!", true, AccountRole.Trainer);
        await PromoteToPlatformAsync(app, tenant.Id);
        using var client = app.Client();
        using var login = await app.LoginAsync(client, null, "owner@example.com", "OwnerPassword1!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var session = await login.Content.ReadFromJsonAsync<AccountResponse>();
        Assert.Null(session!.GymId);
        Assert.Equal(AccountRole.SuperAdmin, session.Role);
        Assert.True(session.IsPlatformAdministrator);
        Assert.Empty((await client.GetFromJsonAsync<MembershipResponse[]>("/api/account/memberships"))!);
        using var select = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = gym });
        Assert.Equal(HttpStatusCode.Forbidden, select.StatusCode);
        Assert.Equal("Las cuentas de plataforma no pueden entrar a un gimnasio.", (await select.Content.ReadFromJsonAsync<ProblemDetails>())!.Title);
        Assert.Null((await client.GetFromJsonAsync<AccountResponse>("/api/account/me"))!.GymId);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/students/roster")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/gyms")).StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        // The persisted membership is ignored for authority, never deleted.
        Assert.True(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships
            .AnyAsync(m => m.AccountId == tenant.Id && m.GymId == gym && m.IsAccepted && m.IsEnabled));
    }

    [Fact]
    public async Task SelectedCookie_AfterPersonBecomesPlatformAdministrator_IsRejected()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var tenant = await app.CreateAccountAsync(gym, "owner@example.com", "OwnerPassword1!", true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "owner@example.com", "OwnerPassword1!")).StatusCode);
        Assert.Equal(gym, (await client.GetFromJsonAsync<AccountResponse>("/api/account/me"))!.GymId);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/students/roster")).StatusCode);
        await PromoteToPlatformAsync(app, tenant.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/students/roster")).StatusCode);
    }

    [Fact]
    public async Task TenantInvite_ToPlatformAdministrator_IsRefusedWithoutPendingMembership()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var platform = await app.CreateGlobalAsync("platform@example.com", "GlobalPassword1!");
        await app.CreateAccountAsync(gym, "actor@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        using var actor = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(actor, gym, "actor@example.invalid", "CorrectPassword1!")).StatusCode);
        using var response = await app.PostAsync(actor, "/api/accounts/invitations", TestInvites.Request("platform", "platform@example.com", AccountRole.Trainer));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.False(await db.GymMemberships.AnyAsync(m => m.AccountId == platform));
        Assert.False(await db.ActivationInvitations.AnyAsync(i => i.AccountId == platform));
    }

    [Fact]
    public async Task TenantAcceptance_ByPersonPromotedToPlatform_IsRefusedWithoutAdmission()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var other = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(other, "person@example.com", "PersonPassword1!", true, AccountRole.Trainer);
        await app.CreateAccountAsync(gym, "actor@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        using var actor = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(actor, gym, "actor@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(actor, "/api/accounts/invitations",
            TestInvites.Request("existing", "person@example.com", AccountRole.Trainer))).StatusCode);
        var token = await InvitationTokenAsync(app, person.Id);
        await PromoteToPlatformAsync(app, person.Id);
        using var owner = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(owner, null, "person@example.com", "PersonPassword1!")).StatusCode);
        using var accept = await app.PostAsync(owner, "/api/account/activation/accept", new AcceptMembershipRequest { Token = token });
        Assert.Equal(HttpStatusCode.Forbidden, accept.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships
            .AnyAsync(m => m.AccountId == person.Id && m.GymId == gym && m.IsAccepted));
    }

    [Fact]
    public async Task Provisioning_WithPlatformAdministratorEmail_IsRefusedWithoutCreatingGym()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        await app.CreateGlobalAsync("platform@example.com", "GlobalPassword1!");
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "platform@example.com", "GlobalPassword1!")).StatusCode);
        using var response = await app.PostAsync(client, "/api/gyms/provision", new ProvisionGymRequest("self", "North", "platform@example.com"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(0, await db.Gimnasios.CountAsync());
        Assert.Equal(0, await db.GymMemberships.CountAsync());
    }

    /// <summary>Grants persisted platform authority directly, without rotating the person's stamp.</summary>
    private static async Task PromoteToPlatformAsync(TestApp app, string accountId)
    {
        using var scope = app.Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.Where(u => u.Id == accountId)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsPlatformAdministrator, true));
    }
}
