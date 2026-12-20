using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ActivationTests
{
    [Fact]
    public async Task Provision_RegisteredEmail_RejectsBeforeCreatingGymOrDelivery()
    {
        await using var fixture = await Fixture.CreateAsync();
        Assert.True((await fixture.Users.CreateAsync(new IdentityAccount { Id = "existing", UserName = "existing", Email = "Admin@Example.com" })).Succeeded);
        await Assert.ThrowsAsync<BLL.Exceptions.EmailAlreadyRegisteredException>(() =>
            fixture.Service.ProvisionAsync(new ProvisionGymRequest("request-a", "North", "admin@example.com")));
        Assert.Equal(0, await fixture.Context.Gimnasios.CountAsync());
        Assert.Equal(0, await fixture.Context.GymMemberships.CountAsync());
        Assert.Equal(0, await fixture.Context.ProvisioningRequests.CountAsync());
        Assert.Equal(0, await fixture.Context.ActivationOutbox.CountAsync());
    }

    [Fact]
    public async Task ChangeAdministratorEmail_Pending_RevokesOldLinkAndQueuesNewInvitation()
    {
        await using var fixture = await Fixture.CreateAsync();
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("request-a", "North", "wrong@example.com"));
        var accountId = (await fixture.Context.Users.AsNoTracking().SingleAsync()).Id;
        Assert.True(await fixture.Service.ChangeAdministratorEmailAsync(gymId, accountId, new ChangeAdministratorEmailRequest(" right@example.com ")));
        fixture.Context.ChangeTracker.Clear();
        var user = await fixture.Context.Users.AsNoTracking().SingleAsync();
        Assert.Equal("right@example.com", user.Email);
        Assert.Equal("RIGHT@EXAMPLE.COM", user.NormalizedEmail);
        Assert.False(user.EmailConfirmed);
        var invitations = await fixture.Context.ActivationInvitations.AsNoTracking().ToListAsync();
        Assert.Equal(2, invitations.Count);
        Assert.Single(invitations, i => i.RevokedAt is null && i.ConsumedAt is null);
        var outbox = await fixture.Context.ActivationOutbox.AsNoTracking().ToListAsync();
        Assert.Single(outbox, o => o.ProtectedToken.Length > 0);
    }

    [Fact]
    public async Task ChangeAdministratorEmail_RegisteredEmail_RefusesWithoutChanges()
    {
        await using var fixture = await Fixture.CreateAsync();
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("request-a", "North", "wrong@example.com"));
        var accountId = (await fixture.Context.Users.AsNoTracking().SingleAsync()).Id;
        Assert.True((await fixture.Users.CreateAsync(new IdentityAccount { Id = "other", UserName = "other", Email = "taken@example.com" })).Succeeded);
        await Assert.ThrowsAsync<BLL.Exceptions.EmailAlreadyRegisteredException>(() =>
            fixture.Service.ChangeAdministratorEmailAsync(gymId, accountId, new ChangeAdministratorEmailRequest("taken@example.com")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.ChangeAdministratorEmailAsync(gymId, accountId, new ChangeAdministratorEmailRequest("not-an-email")));
        fixture.Context.ChangeTracker.Clear();
        Assert.Equal("wrong@example.com", (await fixture.Context.Users.AsNoTracking().SingleAsync(u => u.Id == accountId)).Email);
        Assert.Equal(1, await fixture.Context.ActivationOutbox.CountAsync());
    }

    [Fact]
    public async Task ChangeAdministratorEmail_AfterAcceptance_RefusesAsConflict()
    {
        await using var fixture = await Fixture.CreateAsync();
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("request-a", "North", "admin@example.com"));
        var token = await fixture.GetTokenAsync();
        Assert.NotNull(await fixture.Service.ActivateAsync(new ActivateAccountRequest { Token = token, Password = "StrongPassword1!" }));
        var accountId = (await fixture.Context.Users.AsNoTracking().SingleAsync()).Id;
        await Assert.ThrowsAsync<BLL.Exceptions.InvitationAlreadyAcceptedException>(() =>
            fixture.Service.ChangeAdministratorEmailAsync(gymId, accountId, new ChangeAdministratorEmailRequest("new@example.com")));
        Assert.False(await fixture.Service.ChangeAdministratorEmailAsync(gymId, "unknown", new ChangeAdministratorEmailRequest("new@example.com")));
    }
}
