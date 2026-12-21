using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL.DTOs.Activations;
using BLL.Services.Interfaces;
using DAL;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class GymSubscriptionHttpTests
{
    [Theory]
    [InlineData("provenance")]
    [InlineData("role")]
    [InlineData("suspended")]
    public async Task PendingOnboardingException_DeniesMissingProvenanceTenantRoleAndSuspendedGym(string alteration)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        using var scope = app.Factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IActivationService>();
        var gym = await service.ProvisionAsync(new ProvisionGymRequest("denied-onboarding", "Pending", "pending@example.invalid"));
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var invitation = await db.ActivationInvitations.SingleAsync();
        var token = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Static-X.ActivationDelivery.v1", invitation.Id.ToString("N"))
            .Unprotect((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
        if (alteration == "provenance") db.Remove(await db.ProvisioningRequests.SingleAsync());
        if (alteration == "role") invitation.ExpectedRole = AccountRole.Trainer;
        if (alteration == "suspended")
        {
            var state = await db.Set<GymSubscription>().SingleAsync();
            state.StartedAtUtc = DateTime.UtcNow.AddDays(-2);
            state.SuspendedAtUtc = DateTime.UtcNow.AddDays(-1);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IActivationDeliveryRepository>().LeaseDueAsync(DateTimeOffset.UtcNow, default));
        Assert.Null(await service.ActivateAsync(new ActivateAccountRequest { Token = token, Password = "CorrectPassword1!" }));
        Assert.False((await db.GymMemberships.AsNoTracking().SingleAsync()).IsAccepted);
        Assert.False((await db.Gimnasios.AsNoTracking().SingleAsync(g => g.Id == gym)).IsEnabled);
        Assert.Empty(await db.Set<GymSubscriptionEntry>().ToArrayAsync());
    }

    [Fact]
    public async Task PlatformStudent_AllNewGlobalActionsBypassCoverageButRequireCsrf_AndTenantOperationsRemainDenied()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var platform = await app.CreateGlobalAsync("subscription-platform@example.invalid", "CorrectPassword1!");
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = platform, GymId = gym, Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
            db.Alumnos.Add(new Student { GymId = gym, AccountId = platform, FirstName = "Explicit", LastName = "Student", Email = "contact@example.invalid" });
            await db.SaveChangesAsync();
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "subscription-platform@example.invalid", "CorrectPassword1!")).StatusCode);
        foreach (var suffix in new[] { "subscription", "administrators" })
        {
            using var response = await client.GetAsync($"/api/gyms/{gym}/{suffix}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl!.NoStore);
        }
        var price = new { action = "Price", key = Guid.NewGuid(), amountCents = 10000 };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/gyms/{gym}/subscription/operations", price)).StatusCode);
        using var applied = await app.PostAsync(client, $"/api/gyms/{gym}/subscription/operations", price);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.True(applied.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/student/me/routines")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/trainers")).StatusCode);
        using var ordinary = app.Client();
        await app.CreateAccountAsync(gym, "ordinary@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(ordinary, null, "ordinary@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ordinary.GetAsync($"/api/gyms/{gym}/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.PostAsync(ordinary, $"/api/gyms/{gym}/subscription/operations", price)).StatusCode);
        using var anonymous = app.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/gyms/{gym}/administrators")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PendingProvisioning_ExactFirstAdministratorCanReceiveAndAdmit_ButCannotOperateUntilExplicitEnable(bool existingPerson)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var actor = await app.CreateGlobalAsync("operator@example.invalid", "CorrectPassword1!");
        var email = existingPerson ? "existing@example.invalid" : "new@example.invalid";
        if (existingPerson)
        {
            var other = await app.CreateGymAsync();
            await app.CreateAccountAsync(other, email, "CorrectPassword1!", true, AccountRole.Trainer);
        }
        int gym;
        string token;
        string accountId;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var service = arrange.ServiceProvider.GetRequiredService<IActivationService>();
            if (existingPerson)
            {
                await Assert.ThrowsAsync<BLL.Exceptions.EmailAlreadyRegisteredException>(() => service.ProvisionAsync(new ProvisionGymRequest("first-onboarding", "Pending gym", email)));
                return;
            }
            gym = await service.ProvisionAsync(new ProvisionGymRequest("first-onboarding", "Pending gym", email));
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.False((await db.Gimnasios.SingleAsync(g => g.Id == gym)).IsEnabled);
            Assert.Null((await db.Set<GymSubscription>().SingleAsync()).StartedAtUtc);
            Assert.Empty(await db.Set<GymSubscriptionEntry>().ToArrayAsync());
            var invite = await db.ActivationInvitations.SingleAsync();
            accountId = invite.AccountId;
            var delivery = await arrange.ServiceProvider.GetRequiredService<IActivationDeliveryRepository>().LeaseDueAsync(DateTimeOffset.UtcNow, default);
            Assert.NotNull(delivery);
            token = arrange.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Static-X.ActivationDelivery.v1", invite.Id.ToString("N"))
                .Unprotect((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
            if (!existingPerson) Assert.NotNull(await service.ActivateAsync(new ActivateAccountRequest { Token = token, Password = "CorrectPassword1!" }));
        }
        using var owner = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(owner, null, email, "CorrectPassword1!")).StatusCode);
        if (existingPerson)
            Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(owner, "/api/account/activation/accept", new { token })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.PostAsync(owner, "/api/account/memberships/select", new { gymId = gym })).StatusCode);
        using var platform = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(platform, null, "operator@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(platform, $"/api/gyms/{gym}/subscription/operations", new { action = "Enable", key = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(platform, $"/api/gyms/{gym}/subscription/operations", new { action = "Price", key = Guid.NewGuid(), amountCents = 12345 })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(platform, $"/api/gyms/{gym}/subscription/operations", new { action = "Enable", key = Guid.NewGuid() })).StatusCode);
        var balance = await platform.GetFromJsonAsync<JsonElement>($"/api/gyms/{gym}/subscription");
        Assert.Equal(12345, balance.GetProperty("debtCents").GetInt64());
        Assert.Equal("Operational", balance.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(owner, "/api/account/memberships/select", new { gymId = gym })).StatusCode);
        using var check = app.Factory.Services.CreateScope();
        Assert.True((await check.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.SingleAsync(m => m.AccountId == accountId && m.GymId == gym)).IsAccepted);
    }

    [Fact]
    public async Task SuspendResume_RejectsIdleOldCookieWithoutARequestDuringPause_AndKeepsOtherContext()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var first = await app.CreateGymAsync();
        var second = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(first, "two-gyms@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        await app.CreateGlobalAsync("lifecycle@example.invalid", "CorrectPassword1!");
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = account.Id, GymId = second, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        using var idle = app.Client();
        using var other = app.Client();
        foreach (var client in new[] { idle, other })
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "two-gyms@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(idle, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(other, "/api/account/memberships/select", new { gymId = second })).StatusCode);
        using var platform = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(platform, null, "lifecycle@example.invalid", "CorrectPassword1!")).StatusCode);
        foreach (var action in new[] { "Price", "Enable", "Suspend", "Resume" })
            Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(platform, $"/api/gyms/{first}/subscription/operations",
                new { action, key = Guid.NewGuid(), amountCents = action == "Price" ? 10000 : 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await idle.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/account/me")).StatusCode);
    }
}
