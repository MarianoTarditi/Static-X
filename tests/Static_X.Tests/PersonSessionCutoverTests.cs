using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using DAL.Repositories.Interfaces;
using BLL.Services.Interfaces;
using BLL.DTOs.Activations;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class PersonSessionCutoverTests
{
    [Fact]
    public async Task PlatformStudent_GlobalOperationsIgnoreCoverageButTenantCoverageRolesAndCsrfRemainEnforced()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var personId = await app.CreateGlobalAsync("platform-student@example.invalid", "CorrectPassword1!");
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = personId, GymId = gym, Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
            db.Alumnos.Add(new Student { GymId = gym, AccountId = personId, FirstName = "Explicit", LastName = "Student", Email = "student-contact@example.invalid" });
            await db.SaveChangesAsync();
            Assert.Empty(await db.Payments.ToArrayAsync());
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "platform-student@example.invalid", "CorrectPassword1!")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(gym, me.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.Student, me.GetProperty("role").GetInt32());
        Assert.True(me.GetProperty("isPlatformAdministrator").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/gyms")).StatusCode);

        var provision = new ProvisionGymRequest("mixed-student-platform", "Platform operation", "pending-admin@example.invalid");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/gyms/provision", provision)).StatusCode);
        using var created = await app.PostAsync(client, "/api/gyms/provision", provision);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var provisionedGym = await created.Content.ReadFromJsonAsync<int>();
        Assert.True(provisionedGym > 0 && provisionedGym != gym);
        string pendingId;
        using (var lookup = app.Factory.Services.CreateScope())
            pendingId = (await lookup.ServiceProvider.GetRequiredService<StaticXDbContext>().ProvisioningRequests.SingleAsync()).InitialAdminAccountId;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/gyms/{provisionedGym}/administrators/pending")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/gyms/{provisionedGym}/administrators/invitations")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(client, $"/api/gyms/{provisionedGym}/administrators/{pendingId}/invitation", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(client, $"/api/gyms/{provisionedGym}/administrators/{pendingId}/invitation/cancel", null)).StatusCode);

        using var tenant = await client.GetAsync("/api/student/me/routine");
        Assert.Equal(HttpStatusCode.Forbidden, tenant.StatusCode);
        Assert.Equal("Se requiere cobertura de pagos vigente.", (await tenant.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/trainers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/students")).StatusCode);
        var retained = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(gym, retained.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.Student, retained.GetProperty("role").GetInt32());
        using var check = app.Factory.Services.CreateScope();
        Assert.Empty(await check.ServiceProvider.GetRequiredService<StaticXDbContext>().Payments.ToArrayAsync());
    }

    [Theory]
    [InlineData(AccountRole.Trainer)]
    [InlineData(AccountRole.GymAdmin)]
    public async Task PlatformPerson_WithTenantMembershipRetainsSeparateAuthorityWithoutTenantRoleBypass(AccountRole role)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var personId = await app.CreateGlobalAsync("platform-member@example.invalid", "CorrectPassword1!");
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = personId, GymId = gym, Role = role, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "platform-member@example.invalid", "CorrectPassword1!")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(personId, me.GetProperty("id").GetString());
        Assert.Equal(gym, me.GetProperty("gymId").GetInt32());
        Assert.Equal((int)role, me.GetProperty("role").GetInt32());
        Assert.True(me.GetProperty("isPlatformAdministrator").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/gyms")).StatusCode);
        Assert.Equal(role == AccountRole.GymAdmin ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/trainers")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = gym })).StatusCode);
        var selected = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal((int)role, selected.GetProperty("role").GetInt32());
        Assert.True(selected.GetProperty("isPlatformAdministrator").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/gyms")).StatusCode);
    }

    [Theory]
    [InlineData("acceptance")]
    [InlineData("enablement")]
    [InlineData("blocking")]
    [InlineData("revision")]
    [InlineData("role")]
    [InlineData("missing")]
    public async Task SelectedCookie_RevalidatesEachMembershipAuthorityFieldWithoutRevokingAnotherContext(string change)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var (person, first, second) = await TwoMembershipsAsync(app);
        using var selected = app.Client();
        using var other = app.Client();
        foreach (var client in new[] { selected, other })
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, person.Email!, "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(selected, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(other, "/api/account/memberships/select", new { gymId = second })).StatusCode);
        using (var mutate = app.Factory.Services.CreateScope())
        {
            var db = mutate.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = await db.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == first);
            switch (change)
            {
                case "acceptance": membership.IsAccepted = false; break;
                case "enablement": membership.IsEnabled = false; break;
                case "blocking": membership.IsBlocked = true; break;
                case "revision": membership.Revision = Guid.NewGuid(); break;
                case "role": membership.Role = AccountRole.GymAdmin; break;
                case "missing": db.GymMemberships.Remove(membership); break;
                default: throw new ArgumentOutOfRangeException(nameof(change));
            }
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await selected.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/account/me")).StatusCode);
        var retained = await other.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(second, retained.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.GymAdmin, retained.GetProperty("role").GetInt32());
        using var check = app.Factory.Services.CreateScope();
        var user = await check.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.AsNoTracking().SingleAsync();
        Assert.True(person.SecurityStamp == user.SecurityStamp, "Membership drift must not change the person credential stamp.");
    }

    [Fact]
    public async Task EstablishedPersonAcceptance_CommitFailureRollsBackLinkAdmissionClaimAndOutboxThenAllowsRetry()
    {
        var failure = new AcceptanceCommitFailure();
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true, tenantCommitInterceptor: failure);
        var first = await app.CreateGymAsync();
        var second = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(first, "accept-rollback@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        string token;
        string originalStamp;
        string originalHash;
        Guid revision;
        int studentId;
        using (var invite = app.Factory.Services.CreateScope())
        {
            var db = invite.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var identity = await db.Users.AsNoTracking().SingleAsync();
            originalStamp = identity.SecurityStamp!;
            originalHash = identity.PasswordHash!;
            var student = new Student { GymId = second, FirstName = "Explicit", LastName = "Target", Email = "contact@example.invalid" };
            db.Alumnos.Add(student);
            await db.SaveChangesAsync();
            studentId = student.Id;
            Assert.NotNull(await invite.ServiceProvider.GetRequiredService<IActivationService>().InviteAsync(second, AccountRole.GymAdmin,
                new InviteAccountRequest("accept-rollback", person.Email, AccountRole.Student, studentId)));
            var invitation = await db.ActivationInvitations.SingleAsync();
            token = invite.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Static-X.ActivationDelivery.v1", invitation.Id.ToString("N"))
                .Unprotect((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
            revision = (await db.GymMemberships.SingleAsync(m => m.GymId == second)).Revision;
        }
        using var owner = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(owner, null, person.Email, "CorrectPassword1!")).StatusCode);
        failure.Fail = true;
        using var failed = await app.PostAsync(owner, "/api/account/activation/accept", new { token });
        failure.Fail = false;
        Assert.True(failure.ReachedCommit);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.DoesNotContain("Isolated acceptance commit failure", await failed.Content.ReadAsStringAsync());
        using (var check = app.Factory.Services.CreateScope())
        {
            var db = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.Null((await db.Alumnos.SingleAsync(s => s.Id == studentId)).AccountId);
            var membership = await db.GymMemberships.SingleAsync(m => m.GymId == second);
            Assert.False(membership.IsAccepted);
            Assert.False(membership.IsEnabled);
            Assert.Equal(revision, membership.Revision);
            Assert.Null((await db.ActivationInvitations.SingleAsync()).ConsumedAt);
            Assert.NotEmpty((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
            var user = await db.Users.SingleAsync();
            Assert.True(originalStamp == user.SecurityStamp && originalHash == user.PasswordHash, "Failed admission must preserve person credentials.");
        }
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(owner, "/api/account/activation/accept", new { token })).StatusCode);
        using var persisted = app.Factory.Services.CreateScope();
        var result = persisted.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(person.Id, (await result.Alumnos.SingleAsync(s => s.Id == studentId)).AccountId);
        Assert.True((await result.GymMemberships.SingleAsync(m => m.GymId == second)).IsAccepted);
        Assert.True((await result.GymMemberships.SingleAsync(m => m.GymId == second)).IsEnabled);
        Assert.NotEqual(revision, (await result.GymMemberships.SingleAsync(m => m.GymId == second)).Revision);
        Assert.NotNull((await result.ActivationInvitations.SingleAsync()).ConsumedAt);
        Assert.Empty((await result.ActivationOutbox.SingleAsync()).ProtectedToken);
        Assert.Empty(await result.Payments.ToArrayAsync());
        var unchanged = await result.Users.SingleAsync();
        Assert.True(originalStamp == unchanged.SecurityStamp && originalHash == unchanged.PasswordHash, "Successful admission must also preserve person credentials.");
    }

    private sealed class AcceptanceCommitFailure : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
    {
        public bool Fail { get; set; }
        public bool ReachedCommit { get; private set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult> TransactionCommittingAsync(
            System.Data.Common.DbTransaction transaction, Microsoft.EntityFrameworkCore.Diagnostics.TransactionEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                ReachedCommit = true;
                throw new InvalidOperationException("Isolated acceptance commit failure.");
            }
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task LongOpaquePersonIdentifier_CanAuthenticateAndSelectExplicitMembership()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var personId = new string('p', 450);
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var user = new IdentityAccount { Id = personId, UserName = "long-person-key", Email = "long-person@example.invalid", EmailConfirmed = true };
            Assert.True((await arrange.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>().CreateAsync(user, "CorrectPassword1!")).Succeeded);
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = personId, GymId = gym, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "long-person@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = gym })).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(personId, me.GetProperty("id").GetString());
        Assert.Equal(gym, me.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.Trainer, me.GetProperty("role").GetInt32());
    }

    [Fact]
    public async Task OwnMembershipLookup_UsesExplicitMembershipRoleInsteadOfLegacyCredentialMetadata()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var (person, first, second) = await TwoMembershipsAsync(app);
        using (var metadata = app.Factory.Services.CreateScope())
        {
            var db = metadata.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var user = await db.Users.SingleAsync();
            user.GymId = null;
            user.Role = AccountRole.SuperAdmin;
            user.StudentAccessSuspended = true;
            await db.SaveChangesAsync();
        }
        using var lookup = app.Factory.Services.CreateScope();
        var service = lookup.ServiceProvider.GetRequiredService<IAccountService>();
        var trainer = await service.FindByEmailAsync(first, person.Email!);
        var administrator = await service.FindByEmailAsync(second, person.Email!);
        Assert.NotNull(trainer);
        Assert.NotNull(administrator);
        Assert.Equal((person.Id, first, AccountRole.Trainer), (trainer.Id, trainer.GymId, trainer.Role));
        Assert.Equal((person.Id, second, AccountRole.GymAdmin), (administrator.Id, administrator.GymId, administrator.Role));
        Assert.False(administrator.IsPlatformAdministrator);
    }

    [Fact]
    public async Task PersistedCustomClaims_CannotReplaceMembershipOrPlatformAuthority()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var foreign = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, "custom-claims@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using (var claims = app.Factory.Services.CreateScope())
        {
            var users = claims.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
            var user = (await users.FindByIdAsync(person.Id))!;
            Assert.True((await users.AddClaimsAsync(user, new[]
            {
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, "SuperAdmin"),
                new System.Security.Claims.Claim("gym_id", foreign.ToString()),
                new System.Security.Claims.Claim("membership_revision", Guid.NewGuid().ToString("N")),
                new System.Security.Claims.Claim("platform_admin", "true"),
                new System.Security.Claims.Claim("session_version", "legacy.v0")
            })).Succeeded);
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, person.Email, "CorrectPassword1!")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(gym, me.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.Trainer, me.GetProperty("role").GetInt32());
        Assert.False(me.GetProperty("isPlatformAdministrator").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/gyms")).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EstablishedPersonInvitation_RequiresAuthenticatedOwnerAcceptanceAndNeverReplacesCredentials(bool targetBecameInactive)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var first = await app.CreateGymAsync();
        var second = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(first, "established@example.invalid", "CorrectPassword1!", true, AccountRole.Student);
        await app.CreateAccountAsync(second, "other-owner@example.invalid", "OtherPassword1!", true, AccountRole.Trainer);
        string token;
        string originalStamp;
        string originalHash;
        int studentId;
        using (var invite = app.Factory.Services.CreateScope())
        {
            var db = invite.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Alumnos.Add(new Student { GymId = first, AccountId = person.Id, FirstName = "First", LastName = "Explicit", Email = "first-contact@example.invalid" });
            var student = new Student { GymId = second, FirstName = "Second", LastName = "Explicit", Email = "unrelated-contact@example.invalid" };
            db.Alumnos.Add(student);
            await db.SaveChangesAsync();
            studentId = student.Id;
            var identity = await db.Users.AsNoTracking().SingleAsync(u => u.Id == person.Id);
            originalStamp = identity.SecurityStamp!;
            originalHash = identity.PasswordHash!;
            Assert.Equal(person.Id, (await invite.ServiceProvider.GetRequiredService<IActivationService>().InviteAsync(second, AccountRole.GymAdmin,
                new InviteAccountRequest("existing-owner", person.Email, AccountRole.Student, studentId)))!.AccountId);
            var invitation = await db.ActivationInvitations.SingleAsync();
            Assert.True(invitation.RequiresOwnershipAcceptance);
            Assert.Null((await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == studentId)).AccountId);
            Assert.False((await db.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == second)).IsAccepted);
            token = invite.ServiceProvider.GetRequiredService<IDataProtectionProvider>().CreateProtector("Static-X.ActivationDelivery.v1", invitation.Id.ToString("N"))
                .Unprotect((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
        }
        using var anonymous = app.Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await app.PostAsync(anonymous, "/api/account/activation", new { token, password = "ReplacementPassword9!" })).StatusCode);
        using var wrongOwner = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(wrongOwner, null, "other-owner@example.invalid", "OtherPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.PostAsync(wrongOwner, "/api/account/activation/accept", new { token })).StatusCode);
        using var owner = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(owner, null, person.Email, "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/account/activation/accept", new { token })).StatusCode);
        if (targetBecameInactive)
        {
            using (var deactivate = app.Factory.Services.CreateScope())
                await deactivate.ServiceProvider.GetRequiredService<IStudentRepository>().SetActiveAsync(second, studentId, false, default);
            Assert.Equal(HttpStatusCode.BadRequest, (await app.PostAsync(owner, "/api/account/activation/accept", new { token })).StatusCode);
            using (var failed = app.Factory.Services.CreateScope())
            {
                var db = failed.ServiceProvider.GetRequiredService<StaticXDbContext>();
                Assert.Null((await db.ActivationInvitations.SingleAsync()).ConsumedAt);
                Assert.Null((await db.Alumnos.SingleAsync(s => s.Id == studentId)).AccountId);
                Assert.False((await db.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == second)).IsAccepted);
                Assert.NotEmpty((await db.ActivationOutbox.SingleAsync()).ProtectedToken);
                await failed.ServiceProvider.GetRequiredService<IStudentRepository>().SetActiveAsync(second, studentId, true, default);
            }
        }
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(owner, "/api/account/activation/accept", new { token, password = "IgnoredPassword9!" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.PostAsync(owner, "/api/account/activation/accept", new { token })).StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var unchanged = await persisted.Users.AsNoTracking().SingleAsync(u => u.Id == person.Id);
        Assert.True(originalStamp == unchanged.SecurityStamp && originalHash == unchanged.PasswordHash, "Accepting membership must not replace or revoke person credentials.");
        Assert.Equal(2, await persisted.Alumnos.CountAsync(s => s.AccountId == person.Id));
        Assert.Equal(person.Id, (await persisted.Alumnos.SingleAsync(s => s.Id == studentId)).AccountId);
        var accepted = await persisted.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == second);
        Assert.True(accepted.IsAccepted);
        Assert.True(accepted.IsEnabled);
        Assert.Equal(AccountRole.Student, accepted.Role);
        Assert.Empty(await persisted.Payments.ToArrayAsync());
    }

    [Fact]
    public async Task Selection_RequiresCsrfAndOnlyOwnLiveMembershipSuppliesTenantRole()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var (person, first, second) = await TwoMembershipsAsync(app);
        var foreign = await app.CreateGymAsync();
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, person.Email!, "CorrectPassword1!")).StatusCode);
        using var csrfMissing = await client.PostAsJsonAsync("/api/account/memberships/select", new { gymId = second });
        Assert.Equal(HttpStatusCode.BadRequest, csrfMissing.StatusCode);
        using var selected = await app.PostAsync(client, "/api/account/memberships/select", new { gymId = second, role = 4, accountId = "another-person" });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        var session = await selected.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(second, session.GetProperty("gymId").GetInt32());
        Assert.Equal((int)AccountRole.GymAdmin, session.GetProperty("role").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/gyms")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/trainers")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = foreign })).StatusCode);
        await MembershipSessionHttpTests.SetGymEnabledAsync(app, first, false);
        Assert.Equal(HttpStatusCode.NotFound, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        var after = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(second, after.GetProperty("gymId").GetInt32());
    }

    [Fact]
    public async Task MembershipRevocation_IsIndependentAndReenableNeverRevivesOldSelectedCookie()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var (person, first, second) = await TwoMembershipsAsync(app);
        using var firstClient = app.Client();
        using var secondClient = app.Client();
        foreach (var client in new[] { firstClient, secondClient })
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, person.Email!, "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(firstClient, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(secondClient, "/api/account/memberships/select", new { gymId = second })).StatusCode);
        foreach (var enabled in new[] { false, true })
        {
            using var change = app.Factory.Services.CreateScope();
            Assert.True(await change.ServiceProvider.GetRequiredService<IAccountService>().SetTrainerEnabledAsync(first, AccountRole.GymAdmin, person.Id, enabled));
            Assert.Equal(HttpStatusCode.Unauthorized, (await firstClient.GetAsync("/api/account/me")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await secondClient.GetAsync("/api/account/me")).StatusCode);
            var user = await change.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.AsNoTracking().SingleAsync();
            Assert.True(person.SecurityStamp == user.SecurityStamp, "Membership state must never rotate the person stamp.");
            Assert.True(user.IsEnabled);
        }
        using var fresh = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(fresh, null, person.Email!, "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(fresh, "/api/account/memberships/select", new { gymId = first })).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasswordOperations_RevokePersonOnlyAndEverySelectedContextWithoutChangingMembershipRevisions(bool reset)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var (person, first, second) = await TwoMembershipsAsync(app);
        using var unselected = app.Client();
        using var selected = app.Client();
        using var otherContext = app.Client();
        foreach (var client in new[] { unselected, selected, otherContext })
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, person.Email!, "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(selected, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(otherContext, "/api/account/memberships/select", new { gymId = second })).StatusCode);
        Guid[] revisions;
        using (var before = app.Factory.Services.CreateScope())
            revisions = await before.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.OrderBy(m => m.GymId).Select(m => m.Revision).ToArrayAsync();
        if (reset)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await app.PostAsync(unselected, "/api/account/forgot-password", new { email = person.Email })).StatusCode);
            string token;
            using (var recovery = app.Factory.Services.CreateScope())
            {
                var row = await recovery.ServiceProvider.GetRequiredService<StaticXDbContext>().PasswordRecoveryOutbox.SingleAsync();
                token = recovery.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                    .CreateProtector("Static-X.PasswordRecoveryDelivery.v1", row.Id.ToString("N")).Unprotect(row.ProtectedPayload);
            }
            Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(unselected, "/api/account/reset-password", new { token, newPassword = "NewPassword2!" })).StatusCode);
        }
        else Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(selected, "/api/account/change-password", new { currentPassword = "CorrectPassword1!", newPassword = "NewPassword2!" })).StatusCode);
        foreach (var client in new[] { unselected, selected, otherContext })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
        using var check = app.Factory.Services.CreateScope();
        Assert.Equal(revisions, await check.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.OrderBy(m => m.GymId).Select(m => m.Revision).ToArrayAsync());
    }

    [Fact]
    public async Task Selection_RechecksOriginalPersonStampAtTheRepositoryBoundary()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var (person, first, _) = await TwoMembershipsAsync(app);
        using (var change = app.Factory.Services.CreateScope())
            Assert.True(await change.ServiceProvider.GetRequiredService<IAccountService>().ChangePasswordAsync(person.Id,
                new BLL.DTOs.Accounts.ChangePasswordRequest { CurrentPassword = "CorrectPassword1!", NewPassword = "NewPassword2!" }));
        using var select = app.Factory.Services.CreateScope();
        Assert.Null(await select.ServiceProvider.GetRequiredService<IAccountService>().SelectMembershipAsync(person.Id, first, person.SecurityStamp!));
        Assert.Equal(2, await select.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.CountAsync(m => m.IsAccepted && m.IsEnabled));
    }

    [Fact]
    public async Task PlatformFlagRevocation_RejectsExistingCookieWithoutInferringLegacyRole()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var id = await app.CreateGlobalAsync("revoke-platform@example.invalid", "CorrectPassword1!");
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "revoke-platform@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/gyms")).StatusCode);
        using (var revoke = app.Factory.Services.CreateScope())
            await revoke.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.Where(u => u.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsPlatformAdministrator, false));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/gyms")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("legacy.v0")]
    public async Task CookieValidation_RejectsMissingOrLegacyVersionEvenWithValidPersonStampAndMembership(string? version)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "cookie-version@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var genuine = app.Client();
        using var login = await app.LoginAsync(genuine, null, "cookie-version@example.invalid", "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var options = app.Factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), c => c.StartsWith(options.Cookie.Name + "="));
        var ticket = options.TicketDataFormat.Unprotect(cookie.Split(';')[0][(options.Cookie.Name!.Length + 1)..])!;
        var identity = (System.Security.Claims.ClaimsIdentity)ticket.Principal.Identity!;
        identity.RemoveClaim(identity.FindFirst("session_version"));
        if (version is not null) identity.AddClaim(new System.Security.Claims.Claim("session_version", version));
        using var legacy = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        legacy.DefaultRequestHeaders.Add("Cookie", options.Cookie.Name + "=" + options.TicketDataFormat.Protect(ticket));
        Assert.Equal(HttpStatusCode.Unauthorized, (await legacy.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await genuine.GetAsync("/api/account/me")).StatusCode);
    }

    [Fact]
    public async Task NullLegacyGymAndSuperAdminMetadataNeverGrantPlatformAuthority()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var user = new IdentityAccount { UserName = "not-platform", Email = "not-platform@example.invalid", GymId = null, Role = AccountRole.SuperAdmin, EmailConfirmed = true };
            Assert.True((await arrange.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>().CreateAsync(user, "CorrectPassword1!")).Succeeded);
        }
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "not-platform@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/gyms")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/students")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.False(me.GetProperty("isPlatformAdministrator").GetBoolean());
        Assert.Equal(JsonValueKind.Null, me.GetProperty("role").ValueKind);
    }

    [Fact]
    public async Task GlobalNormalizedEmailIsUniqueAndSnapshotMatchesCurrentModel()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "unique@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        var otherGym = await app.CreateGymAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Users.Add(new IdentityAccount { UserName = "duplicate", Email = "UNIQUE@example.invalid", NormalizedEmail = "UNIQUE@EXAMPLE.INVALID", GymId = otherGym, Role = AccountRole.Student });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Equal(1, await db.Users.CountAsync());
        using var model = new StaticXDbContext(new DbContextOptionsBuilder<StaticXDbContext>().UseSqlServer("Server=unused;Database=offline;Integrated Security=true").Options);
        Assert.False(model.Database.HasPendingModelChanges());
    }

    private static async Task<(IdentityAccount Person, int First, int Second)> TwoMembershipsAsync(AccountHttpTests.TestApp app)
    {
        var first = await app.CreateGymAsync();
        var second = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(first, "two-memberships@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.Add(new GymMembership { AccountId = account.Id, GymId = second, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
        return (await db.Users.AsNoTracking().SingleAsync(), first, second);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task GlobalLogin_ZeroOneManyMembershipsNeverInferTenantAuthority(int count)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, "person-session@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (count == 0) await db.GymMemberships.ExecuteDeleteAsync();
            if (count == 2)
            {
                var second = new Gym { Name = "Second membership" };
                db.Gimnasios.Add(second);
                await db.SaveChangesAsync();
                db.GymMemberships.Add(new GymMembership { AccountId = person.Id, GymId = second.Id, Role = AccountRole.GymAdmin, IsEnabled = true, IsAccepted = true });
                await db.SaveChangesAsync();
            }
        }
        using var client = app.Client();
        using var login = await app.LoginAsync(client, null, person.Email, "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(person.Id, body.GetProperty("id").GetString());
        if (count == 1) Assert.Equal(gym, body.GetProperty("gymId").GetInt32());
        else
        {
            Assert.Equal(JsonValueKind.Null, body.GetProperty("gymId").ValueKind);
            Assert.Equal(JsonValueKind.Null, body.GetProperty("role").ValueKind);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/students")).StatusCode);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/account/me")).StatusCode);
        using var options = await client.GetAsync("/api/account/memberships");
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        Assert.Equal(count, (await options.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        if (count == 0)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(client, "/api/account/change-password", new { currentPassword = "CorrectPassword1!", newPassword = "NewPassword2!" })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
        }
    }
}
