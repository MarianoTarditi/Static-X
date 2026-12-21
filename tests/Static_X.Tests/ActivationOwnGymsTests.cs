using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ActivationTests
{
    private static async Task<(int GymId, string AccountId)> CreateActiveAdministratorAsync(Fixture fixture, string email = "owner@example.com")
    {
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("first-" + email, "First gym", email));
        var token = await fixture.GetTokenAsync();
        Assert.NotNull(await fixture.Service.ActivateAsync(new ActivateAccountRequest { Token = token, Password = "StrongPassword1!" }));
        fixture.Context.ChangeTracker.Clear();
        return (gymId, (await fixture.Context.Users.AsNoTracking().SingleAsync()).Id);
    }

    private static async Task<string> TokenForAsync(Fixture fixture, Guid invitationId)
    {
        var payload = await fixture.Context.ActivationOutbox.AsNoTracking().SingleAsync(o => o.InvitationId == invitationId);
        return fixture.Unprotect(invitationId, payload.ProtectedToken);
    }

    [Fact]
    public async Task Provision_ExistingGymAdministrator_AssignsAcceptedMembershipWithoutInvitationOrEmail()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (_, accountId) = await CreateActiveAdministratorAsync(fixture);
        var outbox = await fixture.Context.ActivationOutbox.CountAsync();
        var stamp = (await fixture.Context.Users.AsNoTracking().SingleAsync()).SecurityStamp;
        var second = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("second", "Second gym", "OWNER@example.com"));
        fixture.Context.ChangeTracker.Clear();
        Assert.Equal(1, await fixture.Context.Users.CountAsync());
        var membership = await fixture.Context.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == second);
        Assert.Equal(accountId, membership.AccountId);
        Assert.Equal(AccountRole.GymAdmin, membership.Role);
        Assert.True(membership.IsAccepted && membership.IsEnabled);
        Assert.False(await fixture.Context.ActivationInvitations.AnyAsync(i => i.GymId == second));
        Assert.Equal(outbox, await fixture.Context.ActivationOutbox.CountAsync());
        Assert.Equal(stamp, (await fixture.Context.Users.AsNoTracking().SingleAsync()).SecurityStamp);
        Assert.False((await fixture.Context.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == second)).IsEnabled);
        Assert.Null((await fixture.Context.Set<GymSubscription>().AsNoTracking().SingleAsync(s => s.GymId == second)).StartedAtUtc);
        Assert.True(await fixture.Service.IsAdministratorAssignedDirectlyAsync(second));
        Assert.Equal(second, await fixture.Service.ProvisionAsync(new ProvisionGymRequest("second", "Second gym", "owner@example.com")));
        Assert.Equal(outbox, await fixture.Context.ActivationOutbox.CountAsync());
    }

    [Fact]
    public async Task Provision_NewPerson_IsInvitedAndNotAssignedDirectly()
    {
        await using var fixture = await Fixture.CreateAsync();
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("new", "New gym", "fresh@example.com"));
        fixture.Context.ChangeTracker.Clear();
        Assert.False((await fixture.Context.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == gymId)).IsAccepted);
        Assert.Equal(1, await fixture.Context.ActivationOutbox.CountAsync());
        Assert.False(await fixture.Service.IsAdministratorAssignedDirectlyAsync(gymId));
    }
    [Fact]
    public async Task Provision_TrainerStudentOrPlatformEmail_IsRefused()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Context.Gimnasios.Add(new Gym { Name = "Other", IsEnabled = true });
        await fixture.Context.SaveChangesAsync();
        var gym = await fixture.Context.Gimnasios.SingleAsync();
        var trainer = new IdentityAccount { Id = "trainer", UserName = "trainer", Email = "trainer@example.com", EmailConfirmed = true };
        Assert.True((await fixture.Users.CreateAsync(trainer, "StrongPassword1!")).Succeeded);
        fixture.Context.GymMemberships.Add(new GymMembership { AccountId = "trainer", GymId = gym.Id, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
        Assert.True((await fixture.Users.CreateAsync(new IdentityAccount { Id = "student", UserName = "student", Email = "student@example.com", EmailConfirmed = true }, "StrongPassword1!")).Succeeded);
        fixture.Context.GymMemberships.Add(new GymMembership { AccountId = "student", GymId = gym.Id, Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
        var platform = new IdentityAccount { Id = "platform", UserName = "platform", Email = "platform@example.com", EmailConfirmed = true, IsPlatformAdministrator = true };
        Assert.True((await fixture.Users.CreateAsync(platform, "StrongPassword1!")).Succeeded);
        await fixture.Context.SaveChangesAsync();
        await Assert.ThrowsAsync<BLL.Exceptions.EmailAlreadyRegisteredException>(() =>
            fixture.Service.ProvisionAsync(new ProvisionGymRequest("t", "North", "trainer@example.com")));
        await Assert.ThrowsAsync<BLL.Exceptions.EmailAlreadyRegisteredException>(() =>
            fixture.Service.ProvisionAsync(new ProvisionGymRequest("s", "North", "student@example.com")));
        await Assert.ThrowsAsync<BLL.Exceptions.PlatformTenantAccessException>(() =>
            fixture.Service.ProvisionAsync(new ProvisionGymRequest("p", "North", "platform@example.com")));
        Assert.Equal(1, await fixture.Context.Gimnasios.CountAsync());
        Assert.Equal(0, await fixture.Context.ActivationOutbox.CountAsync());
    }

    [Fact]
    public async Task ChangeAdministratorEmail_ToExistingGymAdministrator_AssignsSeatDirectlyAndRemovesPlaceholder()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (_, ownerId) = await CreateActiveAdministratorAsync(fixture);
        var gymId = await fixture.Service.ProvisionAsync(new ProvisionGymRequest("second", "Second gym", "wrong@example.com"));
        var placeholder = (await fixture.Context.Users.AsNoTracking().SingleAsync(u => u.Id != ownerId)).Id;
        Assert.True(await fixture.Service.ChangeAdministratorEmailAsync(gymId, placeholder, new ChangeAdministratorEmailRequest("owner@example.com")));
        fixture.Context.ChangeTracker.Clear();
        Assert.False(await fixture.Context.Users.AnyAsync(u => u.Id == placeholder));
        Assert.Equal(ownerId, (await fixture.Context.ProvisioningRequests.AsNoTracking().SingleAsync(r => r.GymId == gymId)).InitialAdminAccountId);
        var membership = await fixture.Context.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == gymId);
        Assert.Equal(ownerId, membership.AccountId);
        Assert.True(membership.IsAccepted && membership.IsEnabled);
        Assert.False(await fixture.Context.ActivationInvitations.AnyAsync(i => i.GymId == gymId));
    }
    [Fact]
    public async Task CreateOwnGym_ActiveAdministrator_CreatesDisabledGymWithAcceptedMembershipIdempotently()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (_, accountId) = await CreateActiveAdministratorAsync(fixture);
        var stamp = (await fixture.Context.Users.AsNoTracking().SingleAsync()).SecurityStamp!;
        var outbox = await fixture.Context.ActivationOutbox.CountAsync();
        var gymId = await fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("k1", "  Sede Centro "));
        Assert.NotNull(gymId);
        Assert.Equal(gymId, await fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("k1", "Sede Centro")));
        await Assert.ThrowsAsync<BLL.Exceptions.ProvisioningConflictException>(() =>
            fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("k1", "Otro nombre")));
        fixture.Context.ChangeTracker.Clear();
        var gym = await fixture.Context.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == gymId);
        Assert.Equal("Sede Centro", gym.Name);
        Assert.False(gym.IsEnabled);
        Assert.Null((await fixture.Context.Set<GymSubscription>().AsNoTracking().SingleAsync(s => s.GymId == gymId)).StartedAtUtc);
        var membership = await fixture.Context.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == gymId);
        Assert.Equal(accountId, membership.AccountId);
        Assert.Equal(AccountRole.GymAdmin, membership.Role);
        Assert.True(membership.IsAccepted && membership.IsEnabled);
        Assert.Equal(outbox, await fixture.Context.ActivationOutbox.CountAsync());
        Assert.Null(await fixture.Service.CreateOwnGymAsync(accountId, "stale-stamp", new CreateOwnGymRequest("k2", "Sede Norte")));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("k3", " ")));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("k3", new string('a', 201))));
    }

    [Fact]
    public async Task CreateOwnGym_LimitsPendingSelfCreatedGyms()
    {
        await using var fixture = await Fixture.CreateAsync();
        var (_, accountId) = await CreateActiveAdministratorAsync(fixture);
        var stamp = (await fixture.Context.Users.AsNoTracking().SingleAsync()).SecurityStamp!;
        Assert.NotNull(await fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("a", "A")));
        Assert.NotNull(await fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("b", "B")));
        await Assert.ThrowsAsync<BLL.Exceptions.PendingGymLimitException>(() =>
            fixture.Service.CreateOwnGymAsync(accountId, stamp, new CreateOwnGymRequest("c", "C")));
    }

    [Fact]
    public async Task CreateOwnGym_TrainerStudentOrPlatform_IsRefused()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Context.Gimnasios.Add(new Gym { Name = "Other", IsEnabled = true });
        await fixture.Context.SaveChangesAsync();
        var gym = await fixture.Context.Gimnasios.SingleAsync();
        foreach (var (id, role) in new[] { ("trainer", AccountRole.Trainer), ("student", AccountRole.Student) })
        {
            Assert.True((await fixture.Users.CreateAsync(new IdentityAccount { Id = id, UserName = id, Email = id + "@example.com", EmailConfirmed = true }, "StrongPassword1!")).Succeeded);
            fixture.Context.GymMemberships.Add(new GymMembership { AccountId = id, GymId = gym.Id, Role = role, IsAccepted = true, IsEnabled = true });
        }
        Assert.True((await fixture.Users.CreateAsync(new IdentityAccount { Id = "platform", UserName = "platform", Email = "platform@example.com", EmailConfirmed = true, IsPlatformAdministrator = true }, "StrongPassword1!")).Succeeded);
        await fixture.Context.SaveChangesAsync();
        fixture.Context.ChangeTracker.Clear();
        foreach (var id in new[] { "trainer", "student" })
        {
            var stamp = (await fixture.Context.Users.AsNoTracking().SingleAsync(u => u.Id == id)).SecurityStamp!;
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => fixture.Service.CreateOwnGymAsync(id, stamp, new CreateOwnGymRequest(id, "Mine")));
        }
        var platformStamp = (await fixture.Context.Users.AsNoTracking().SingleAsync(u => u.Id == "platform")).SecurityStamp!;
        await Assert.ThrowsAsync<BLL.Exceptions.PlatformTenantAccessException>(() =>
            fixture.Service.CreateOwnGymAsync("platform", platformStamp, new CreateOwnGymRequest("p", "Mine")));
        Assert.Equal(1, await fixture.Context.Gimnasios.CountAsync());
    }
}
