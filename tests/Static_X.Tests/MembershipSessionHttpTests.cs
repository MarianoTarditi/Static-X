using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class MembershipSessionHttpTests
{
    [Fact]
    public async Task PersonRecovery_LegacyTenantSnapshotCannotRebindCoalescingDeliveryOrReset()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var originalGym = await app.CreateGymAsync();
        var changedGym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(originalGym, "snapshot@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        var now = DateTimeOffset.UtcNow;
        Guid requestId;
        string originalPayload;
        using (var enqueue = app.Factory.Services.CreateScope())
        {
            var repository = enqueue.ServiceProvider.GetRequiredService<IAccountRepository>();
            await repository.EnqueueAsync(person.Email, now, default);
            var db = enqueue.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var row = await db.PasswordRecoveryOutbox.AsNoTracking().SingleAsync();
            requestId = row.Id;
            originalPayload = row.ProtectedPayload;
            Assert.Equal(originalGym, row.GymId);
            Assert.Equal(AccountRole.Trainer, row.Role);
            // Simulate the removal of a legacy tenant binding without changing the person's credentials.
            // These columns remain only until the coordinated identity/session cutover.
            var identity = await db.Users.SingleAsync(u => u.Id == person.Id);
            identity.GymId = changedGym;
            identity.Role = AccountRole.GymAdmin;
            await db.SaveChangesAsync();
        }
        string token;
        using (var delivery = app.Factory.Services.CreateScope())
        {
            var repository = delivery.ServiceProvider.GetRequiredService<IAccountRepository>();
            await repository.EnqueueAsync(person.Email, now.AddSeconds(1), default);
            await repository.CleanupAsync(now.AddSeconds(1), default);
            var db = delivery.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var pending = Assert.Single(await db.PasswordRecoveryOutbox.AsNoTracking().ToArrayAsync());
            Assert.Equal(requestId, pending.Id);
            Assert.True(originalPayload == pending.ProtectedPayload, "Tenant metadata changes must not replace or erase person-bound recovery.");
            Assert.Null(pending.LeaseOwner);
            var lease = await repository.LeaseDueAsync(now.AddSeconds(1), default);
            Assert.NotNull(lease);
            Assert.Equal(requestId, lease.RequestId);
            Assert.Equal(person.Email, lease.Email);
            Assert.True(await repository.IsCurrentAsync(lease, now.AddSeconds(1), default));
            token = delivery.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Static-X.PasswordRecoveryDelivery.v1", requestId.ToString("N")).Unprotect(lease.ProtectedPayload);
        }
        using var client = app.Client();
        using var reset = await app.PostAsync(client, "/api/account/reset-password", new { token, newPassword = "NewPassword2!", gymId = originalGym, role = 4 });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var identityAfter = await persisted.Users.SingleAsync(u => u.Id == person.Id);
        Assert.Equal(changedGym, identityAfter.GymId);
        Assert.Equal(AccountRole.GymAdmin, identityAfter.Role);
        var consumed = await persisted.PasswordRecoveryOutbox.SingleAsync();
        Assert.NotNull(consumed.ConsumedAt);
        Assert.Empty(consumed.ProtectedPayload);
        Assert.Null(consumed.LeaseOwner);
        Assert.Null(consumed.LeaseExpiresAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(999)]
    public async Task PersonRecovery_UniqueEmailDoesNotRequireOrSelectGym(int? legacyGymSelector)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, "person@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var client = app.Client();
        using var response = await app.PostAsync(client, "/api/account/forgot-password",
            new { email = "PERSON@example.invalid", gymId = legacyGymSelector });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var request = Assert.Single(await db.PasswordRecoveryOutbox.AsNoTracking().ToArrayAsync());
        Assert.Equal(person.Id, request.AccountId);
        Assert.Null(request.ConsumedAt);
        Assert.NotEmpty(request.ProtectedPayload);
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, true)]
    [InlineData(1, false, true)]
    [InlineData(1, true, false)]
    public async Task PersonRecovery_GlobalUniquenessRejectsDuplicateAndSelectorCannotRebindCredential(int? legacyGymSelector, bool duplicateConfirmed, bool duplicateEnabled)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var firstGym = await app.CreateGymAsync();
        var secondGym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(firstGym, "duplicate@example.invalid", "FirstPassword1!", true);
        using (var duplicate = app.Factory.Services.CreateScope())
        {
            var candidateDb = duplicate.ServiceProvider.GetRequiredService<StaticXDbContext>();
            candidateDb.Users.Add(new IdentityAccount
            {
                UserName = "duplicate-attempt",
                Email = "DUPLICATE@example.invalid",
                NormalizedEmail = "DUPLICATE@EXAMPLE.INVALID",
                GymId = secondGym,
                Role = AccountRole.Student,
                EmailConfirmed = duplicateConfirmed,
                IsEnabled = duplicateEnabled
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => candidateDb.SaveChangesAsync());
        }
        var before = await app.LogoutStateAsync();
        using var client = app.Client();
        using var response = await app.PostAsync(client, "/api/account/forgot-password",
            new { email = "duplicate@example.invalid", gymId = legacyGymSelector });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var acknowledgment = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "message" }, acknowledgment.EnumerateObject().Select(property => property.Name));
        Assert.Equal("Si existe una cuenta que cumple los requisitos, se enviarán instrucciones para restablecer la contraseña.", acknowledgment.GetProperty("message").GetString());
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(person.Id, (await db.PasswordRecoveryOutbox.SingleAsync()).AccountId);
        Assert.Equal(1, await db.Users.CountAsync());
        Assert.True(before == await app.LogoutStateAsync(), "Rejected duplicate creation and legacy selection must not mutate the person or grant memberships.");
    }

    [Fact]
    public async Task PersonRecovery_MembershipAndGymRevocationPreservesTokenAndResetLeavesAccessStateUnchanged()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var firstGym = await app.CreateGymAsync();
        var secondGym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(firstGym, "recover@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var client = app.Client();
        using var queued = await app.PostAsync(client, "/api/account/forgot-password", new { email = person.Email });
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        string token;
        Guid requestId;
        string originalStamp;
        var disabledRevision = Guid.NewGuid();
        var otherRevision = Guid.NewGuid();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var firstMembership = await db.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == firstGym);
            firstMembership.IsEnabled = false;
            firstMembership.Revision = disabledRevision;
            db.GymMemberships.Add(
                new GymMembership
                {
                    AccountId = person.Id,
                    GymId = secondGym,
                    Role = AccountRole.Student,
                    IsEnabled = false,
                    StudentAccessSuspended = true,
                    Revision = otherRevision
                });
            (await db.Gimnasios.SingleAsync(g => g.Id == firstGym)).IsEnabled = false;
            await db.SaveChangesAsync();
            var row = await db.PasswordRecoveryOutbox.SingleAsync();
            requestId = row.Id;
            originalStamp = (await db.Users.SingleAsync(u => u.Id == person.Id)).SecurityStamp!;
            token = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Static-X.PasswordRecoveryDelivery.v1", row.Id.ToString("N")).Unprotect(row.ProtectedPayload);
        }
        using var reset = await app.PostAsync(client, "/api/account/reset-password", new { token, newPassword = "NewPassword2!" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.False(reset.Headers.Contains("Set-Cookie"));
        using var replay = await app.PostAsync(client, "/api/account/reset-password", new { token, newPassword = "ReplayPassword3!" });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var memberships = await persisted.GymMemberships.AsNoTracking().OrderBy(m => m.GymId).ToArrayAsync();
        Assert.Equal(2, memberships.Length);
        Assert.False(memberships[0].IsEnabled);
        Assert.Equal(disabledRevision, memberships[0].Revision);
        Assert.False(memberships[1].IsEnabled);
        Assert.True(memberships[1].StudentAccessSuspended);
        Assert.Equal(otherRevision, memberships[1].Revision);
        Assert.False((await persisted.Gimnasios.SingleAsync(g => g.Id == firstGym)).IsEnabled);
        var consumed = await persisted.PasswordRecoveryOutbox.SingleAsync(o => o.Id == requestId);
        Assert.NotNull(consumed.ConsumedAt);
        Assert.Empty(consumed.ProtectedPayload);
        Assert.Null(consumed.LeaseOwner);
        Assert.Null(consumed.NextAttemptAt);
        var identity = await persisted.Users.SingleAsync(u => u.Id == person.Id);
        Assert.True(originalStamp != identity.SecurityStamp, "Recovery must rotate the person stamp despite disabled memberships.");
        Assert.True(identity.IsEnabled);
        Assert.True(identity.EmailConfirmed);
        var users = check.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        Assert.True(await users.CheckPasswordAsync(identity, "NewPassword2!"));
        Assert.False(await users.CheckPasswordAsync(identity, "CorrectPassword1!"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
    }

    [Theory]
    [InlineData(1 /* AccountRole.GymAdmin */)]
    [InlineData(2 /* AccountRole.Trainer */)]
    [InlineData(3 /* AccountRole.Student */)]
    public async Task SuspendedGym_AuthenticatesPersonWithoutGrantingTenantAuthority(int roleValue)
    {
        var role = (AccountRole)roleValue;
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(gym, "blocked@example.invalid", "CorrectPassword1!", true, role);
        var before = await app.LogoutStateAsync();
        await SetGymEnabledAsync(app, gym, false);
        using var client = app.Client();
        using var login = await app.LoginAsync(client, gym, account.Email, "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/account/me");
        Assert.Equal(JsonValueKind.Null, me.GetProperty("gymId").ValueKind);
        Assert.Equal(JsonValueKind.Null, me.GetProperty("role").ValueKind);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/students/roster")).StatusCode);
        Assert.True(before == await app.LogoutStateAsync(), "Gym suspension must not change credentials or delete account data.");
    }

    [Theory]
    [InlineData(1 /* AccountRole.GymAdmin */)]
    [InlineData(2 /* AccountRole.Trainer */)]
    [InlineData(3 /* AccountRole.Student */)]
    public async Task SuspendedGym_RejectsPreviouslyIssuedCookieOnNextRequest(int roleValue)
    {
        var role = (AccountRole)roleValue;
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "session@example.invalid", "CorrectPassword1!", true, role);
        using var client = app.Client();
        using var login = await app.LoginAsync(client, gym, "session@example.invalid", "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/account/me")).StatusCode);
        await SetGymEnabledAsync(app, gym, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/students/roster")).StatusCode);
    }

    [Fact]
    public async Task SuspendedGym_PreservesOtherGymAndPlatformSessions()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var suspended = await app.CreateGymAsync();
        var available = await app.CreateGymAsync();
        await app.CreateAccountAsync(suspended, "first@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        await app.CreateAccountAsync(available, "second@example.invalid", "CorrectPassword1!", true, AccountRole.GymAdmin);
        await app.CreateGlobalAsync("platform@example.invalid", "CorrectPassword1!");
        using var first = app.Client();
        using var second = app.Client();
        using var platform = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(first, suspended, "first@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(second, available, "second@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(platform, null, "platform@example.invalid", "CorrectPassword1!")).StatusCode);
        await SetGymEnabledAsync(app, suspended, false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync("/api/account/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.GetAsync("/api/students/roster")).StatusCode);
    }

    [Fact]
    public async Task ReenabledGym_AllowsFreshLoginWithoutChangingCredentialsOrDeletingData()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "resume@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        var before = await app.LogoutStateAsync();
        await SetGymEnabledAsync(app, gym, false);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, "resume@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/account/me")).GetProperty("gymId").ValueKind);
        await SetGymEnabledAsync(app, gym, true);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, "resume@example.invalid", "CorrectPassword1!")).StatusCode);
        Assert.True(before == await app.LogoutStateAsync(), "Gym rehabilitation must preserve credentials and account data.");
    }

    internal static async Task SetGymEnabledAsync(AccountHttpTests.TestApp app, int gymId, bool enabled)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var gym = await db.Gimnasios.SingleAsync(g => g.Id == gymId);
        gym.IsEnabled = enabled;
        await db.SaveChangesAsync();
    }
}
