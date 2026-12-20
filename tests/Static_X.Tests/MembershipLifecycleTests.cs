using System.Net;
using BLL.DTOs.Activations;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using DAL;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class MembershipLifecycleTests
{
    [Fact]
    public async Task LinkedStudentLifecycle_MissingMembershipCannotBeReconstructedFromCredentialOrFicha()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, "missing-student-member@example.invalid", "CorrectPassword1!", true, AccountRole.Student);
        int studentId;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var student = new Student { GymId = gym, AccountId = person.Id, FirstName = "Explicit", LastName = "Student", Email = "unrelated-contact@example.invalid" };
            db.Alumnos.Add(student);
            await db.SaveChangesAsync();
            studentId = student.Id;
            await db.GymMemberships.ExecuteDeleteAsync();
        }
        var before = await app.LogoutStateAsync();
        foreach (var active in new[] { false, true })
        {
            using var change = app.Factory.Services.CreateScope();
            await Assert.ThrowsAsync<InvalidOperationException>(() => change.ServiceProvider.GetRequiredService<IStudentRepository>()
                .SetActiveAsync(gym, studentId, active, default));
        }
        Assert.True(before == await app.LogoutStateAsync(), "Invalid membership must not change credentials or infer new authority.");
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await persisted.GymMemberships.ToArrayAsync());
        var ficha = await persisted.Alumnos.SingleAsync();
        Assert.True(ficha.IsActive);
        Assert.Equal(person.Id, ficha.AccountId);
        Assert.Equal("unrelated-contact@example.invalid", ficha.Email);
    }

    [Fact]
    public async Task PendingTrainerLifecycle_ReenableNeverAdmitsMembershipBeforeActivation()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        string personId;
        Guid revision;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var invitation = await arrange.ServiceProvider.GetRequiredService<IActivationService>().InviteAsync(gym, AccountRole.GymAdmin,
                TestInvites.Request("pending-trainer-state", "pending-trainer@example.invalid", AccountRole.Trainer));
            personId = invitation!.AccountId;
            revision = (await arrange.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.SingleAsync()).Revision;
        }
        var previousEnabled = true;
        foreach (var enabled in new[] { false, false, true, true })
        {
            using var change = app.Factory.Services.CreateScope();
            Assert.True(await change.ServiceProvider.GetRequiredService<IAccountService>().SetTrainerEnabledAsync(gym, AccountRole.GymAdmin, personId, enabled));
            var db = change.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = await db.GymMemberships.AsNoTracking().SingleAsync();
            Assert.False(membership.IsEnabled);
            Assert.False(membership.StudentAccessSuspended);
            if (enabled == previousEnabled) Assert.Equal(revision, membership.Revision);
            else Assert.NotEqual(revision, membership.Revision);
            revision = membership.Revision;
            previousEnabled = enabled;
            var user = await db.Users.AsNoTracking().SingleAsync();
            Assert.True(user.IsEnabled);
            Assert.Equal(!enabled, membership.IsBlocked);
            Assert.Null(user.PasswordHash);
            Assert.False(user.EmailConfirmed);
            Assert.Null((await db.ActivationInvitations.SingleAsync()).ConsumedAt);
        }
    }

    [Fact]
    public async Task Activation_MembershipWriteFailureRollsBackClaimPasswordConfirmationAndAdmission()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var (_, token) = await app.ProvisionAsync();
        Guid revision;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            revision = (await db.GymMemberships.SingleAsync()).Revision;
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectMembershipActivation BEFORE UPDATE ON GymMemberships BEGIN SELECT RAISE(ABORT, 'test admission rejected'); END;");
        }
        using var client = app.Client();
        using var response = await app.PostAsync(client, "/api/account/activation", new { token, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var membership = await persisted.GymMemberships.AsNoTracking().SingleAsync();
        Assert.False(membership.IsEnabled);
        Assert.Equal(revision, membership.Revision);
        var user = await persisted.Users.AsNoTracking().SingleAsync();
        Assert.Null(user.PasswordHash);
        Assert.False(user.EmailConfirmed);
        Assert.Null((await persisted.ActivationInvitations.SingleAsync()).ConsumedAt);
        Assert.NotEmpty((await persisted.ActivationOutbox.SingleAsync()).ProtectedToken);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-role")]
    [InlineData("already-enabled")]
    public async Task PendingMembershipIntegrity_ConsistentlyGatesListingReissueAndDelivery(string scenario)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var (gym, _) = await app.ProvisionAsync();
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (scenario == "missing") await db.GymMemberships.ExecuteDeleteAsync();
            else if (scenario == "wrong-role") await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, AccountRole.Trainer));
            else await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, true));
        }
        var before = await app.LogoutStateAsync();
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var person = await persisted.Users.AsNoTracking().SingleAsync();
        var listing = await check.ServiceProvider.GetRequiredService<IGymRepository>().ListPendingAdministratorsAsync(gym, 0, 20, default);
        Assert.NotNull(listing);
        Assert.Empty(listing.Items);
        Assert.Equal(0, listing.TotalCount);
        Assert.False(await check.ServiceProvider.GetRequiredService<IActivationService>().ReissueAsync(gym, person.Id));
        Assert.Null(await check.ServiceProvider.GetRequiredService<IActivationDeliveryRepository>().LeaseDueAsync(DateTimeOffset.UtcNow, default));
        Assert.True(before == await app.LogoutStateAsync(), "Invalid explicit membership must not cause reissue or delivery mutations.");
    }

    [Fact]
    public async Task CredentialCreation_MembershipWriteFailureRollsBackPersonAndMembershipTogether()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using (var fail = app.Factory.Services.CreateScope())
        {
            var db = fail.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER RejectMembershipInsert BEFORE INSERT ON GymMemberships BEGIN SELECT RAISE(ABORT, 'test membership rejected'); END;");
            await Assert.ThrowsAsync<DbUpdateException>(() => fail.ServiceProvider.GetRequiredService<IAccountService>().CreateAsync(gym,
                new CreateAccountRequest("rollback@example.invalid", "CorrectPassword1!"), AccountRole.Trainer));
        }
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await persisted.Users.ToArrayAsync());
        Assert.Empty(await persisted.GymMemberships.ToArrayAsync());
        Assert.Equal(gym, (await persisted.Gimnasios.SingleAsync()).Id);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-role")]
    [InlineData("drifted-enabled")]
    public async Task TrainerLifecycle_InvalidExplicitMembershipFailsClosedWithoutChangingCredentials(string scenario)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, "invalid-member@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (scenario == "missing") await db.GymMemberships.ExecuteDeleteAsync();
            else if (scenario == "wrong-role") await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, AccountRole.GymAdmin));
            else await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, false));
        }
        var before = await app.LogoutStateAsync();
        using var change = app.Factory.Services.CreateScope();
        Assert.False(await change.ServiceProvider.GetRequiredService<IAccountService>().SetTrainerEnabledAsync(gym, AccountRole.GymAdmin, person.Id, false));
        Assert.True(before == await app.LogoutStateAsync(), "Missing or drifted membership cannot be silently repaired from the legacy identity.");
    }

    [Fact]
    public async Task TrainerLifecycle_MirrorsOnlyTargetMembershipAndRotatesRevisionOnlyOnTransitions()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        var trainer = await app.CreateAccountAsync(gym, "trainer-state@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        var otherRevision = Guid.NewGuid();
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership
            {
                AccountId = trainer.Id,
                GymId = otherGym,
                Role = AccountRole.Student,
                IsEnabled = false,
                StudentAccessSuspended = true,
                Revision = otherRevision
            });
            await db.SaveChangesAsync();
        }
        Guid previous;
        using (var initial = app.Factory.Services.CreateScope())
            previous = (await initial.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.SingleAsync(m => m.GymId == gym)).Revision;
        foreach (var enabled in new[] { false, false, true, true })
        {
            using var change = app.Factory.Services.CreateScope();
            var service = change.ServiceProvider.GetRequiredService<IAccountService>();
            var db = change.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var before = await db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == gym);
            Assert.True(await service.SetTrainerEnabledAsync(gym, AccountRole.GymAdmin, trainer.Id, enabled));
            var after = await db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == gym);
            Assert.Equal(enabled, after.IsEnabled);
            Assert.False(after.StudentAccessSuspended);
            if (before.IsEnabled == enabled) Assert.Equal(previous, after.Revision);
            else Assert.NotEqual(previous, after.Revision);
            previous = after.Revision;
            var other = await db.GymMemberships.AsNoTracking().SingleAsync(m => m.GymId == otherGym);
            Assert.Equal(otherRevision, other.Revision);
            Assert.False(other.IsEnabled);
            Assert.True(other.StudentAccessSuspended);
            Assert.Equal(AccountRole.Student, other.Role);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LinkedStudentLifecycle_MirrorsDerivedSuspensionWithoutAdmittingPendingInvitation(bool pending)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        int studentId;
        string personId;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var student = new Student { GymId = gym, FirstName = "Lifecycle", LastName = "Student", Email = "student-contact@example.invalid" };
            db.Alumnos.Add(student);
            await db.SaveChangesAsync();
            studentId = student.Id;
            if (pending)
            {
                var invitation = await arrange.ServiceProvider.GetRequiredService<IActivationService>().InviteAsync(gym, AccountRole.GymAdmin,
                    TestInvites.Request("student-lifecycle", "student-login@example.invalid", AccountRole.Student, studentId));
                personId = invitation!.AccountId;
            }
            else
            {
                var account = await app.CreateAccountAsync(gym, "student-login@example.invalid", "CorrectPassword1!", true, AccountRole.Student);
                personId = account.Id;
                student.AccountId = personId;
                await db.SaveChangesAsync();
            }
        }
        foreach (var active in new[] { false, false, true, true })
        {
            using var change = app.Factory.Services.CreateScope();
            var db = change.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var before = await db.GymMemberships.AsNoTracking().SingleAsync();
            var repository = change.ServiceProvider.GetRequiredService<IStudentRepository>();
            // A registered student is unenrolled (never deactivated); unenrollment also deactivates its ficha.
            var result = !active && !pending ? await repository.UnenrollAsync(gym, studentId, default) : await repository.SetActiveAsync(gym, studentId, active, default);
            Assert.NotNull(result);
            Assert.Equal(active, result.IsActive);
            var after = await db.GymMemberships.AsNoTracking().SingleAsync();
            Assert.Equal(personId, after.AccountId);
            Assert.Equal(AccountRole.Student, after.Role);
            Assert.Equal(!active, after.StudentAccessSuspended);
            Assert.Equal(active && !pending, after.IsEnabled);
            if (before.StudentAccessSuspended == !active) Assert.Equal(before.Revision, after.Revision);
            else Assert.NotEqual(before.Revision, after.Revision);
            if (pending)
            {
                var user = await db.Users.AsNoTracking().SingleAsync();
                Assert.Null(user.PasswordHash);
                Assert.False(user.EmailConfirmed);
                Assert.Null((await db.ActivationInvitations.AsNoTracking().SingleAsync()).ConsumedAt);
            }
        }
    }

    [Theory]
    [InlineData(AccountRole.GymAdmin)]
    [InlineData(AccountRole.Trainer)]
    [InlineData(AccountRole.Student)]
    public async Task TrustedCredentialCreation_PersistsExplicitMembershipWithUnchangedRole(AccountRole role)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(gym, "created@example.invalid", "CorrectPassword1!", true, role);
        using var check = app.Factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var membership = Assert.Single(await db.GymMemberships.AsNoTracking().ToArrayAsync());
        Assert.Equal(account.Id, membership.AccountId);
        Assert.Equal(gym, membership.GymId);
        Assert.Equal(role, membership.Role);
        Assert.True(membership.IsEnabled);
        Assert.False(membership.StudentAccessSuspended);
        Assert.NotEqual(Guid.Empty, membership.Revision);
    }

    [Fact]
    public async Task ProvisionAndActivation_AdmitOnlyExplicitPendingMembershipAfterPasswordCommit()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var (gym, token) = await app.ProvisionAsync();
        string accountId;
        Guid pendingRevision;
        using (var pending = app.Factory.Services.CreateScope())
        {
            var db = pending.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = Assert.Single(await db.GymMemberships.AsNoTracking().ToArrayAsync());
            accountId = membership.AccountId;
            pendingRevision = membership.Revision;
            Assert.Equal(gym, membership.GymId);
            Assert.Equal(AccountRole.GymAdmin, membership.Role);
            Assert.False(membership.IsEnabled);
            Assert.False((await db.Users.SingleAsync()).EmailConfirmed);
            Assert.Null((await db.Users.SingleAsync()).PasswordHash);
        }
        using var client = app.Client();
        using var invalid = await app.PostAsync(client, "/api/account/activation", new { token, password = "weak" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var failed = app.Factory.Services.CreateScope())
        {
            var db = failed.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = await db.GymMemberships.SingleAsync();
            Assert.False(membership.IsEnabled);
            Assert.Equal(pendingRevision, membership.Revision);
            Assert.Null((await db.ActivationInvitations.SingleAsync()).ConsumedAt);
            Assert.Null((await db.Users.SingleAsync()).PasswordHash);
        }
        using var activated = await app.PostAsync(client, "/api/account/activation", new { token, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var active = await persisted.GymMemberships.SingleAsync();
        Assert.Equal(accountId, active.AccountId);
        Assert.True(active.IsEnabled);
        Assert.NotEqual(pendingRevision, active.Revision);
        Assert.True((await persisted.Users.SingleAsync()).EmailConfirmed);
        Assert.NotNull((await persisted.Users.SingleAsync()).PasswordHash);
        Assert.NotNull((await persisted.ActivationInvitations.SingleAsync()).ConsumedAt);
        Assert.Empty((await persisted.ActivationOutbox.SingleAsync()).ProtectedToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account/me")).StatusCode);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-role")]
    [InlineData("already-enabled")]
    public async Task Activation_InvalidPendingMembershipCannotBeInferredFromLegacyCredentials(string scenario)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var (_, token) = await app.ProvisionAsync();
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (scenario == "missing") await db.GymMemberships.ExecuteDeleteAsync();
            else if (scenario == "wrong-role") await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, AccountRole.Trainer));
            else await db.GymMemberships.ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, true));
        }
        var before = await app.LogoutStateAsync();
        using var client = app.Client();
        using var response = await app.PostAsync(client, "/api/account/activation", new { token, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(before == await app.LogoutStateAsync(), "Invalid membership admission must not change credentials, claim or delivery secrets.");
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Null((await persisted.ActivationInvitations.SingleAsync()).ConsumedAt);
        Assert.Equal(scenario == "missing" ? 0 : 1, await persisted.GymMemberships.CountAsync());
    }

    [Theory]
    [InlineData(AccountRole.Trainer)]
    [InlineData(AccountRole.Student)]
    public async Task TenantInvitationAndActivation_PersistOnlyExplicitTargetMembership(AccountRole role)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        string accountId;
        string token;
        int? studentId = null;
        Guid revision;
        using (var invite = app.Factory.Services.CreateScope())
        {
            var db = invite.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (role == AccountRole.Student)
            {
                var student = new Student { GymId = gym, FirstName = "Explicit", LastName = "Target", Email = "contact@example.invalid" };
                db.Alumnos.Add(student);
                await db.SaveChangesAsync();
                studentId = student.Id;
            }
            var service = invite.ServiceProvider.GetRequiredService<IActivationService>();
            var invited = await service.InviteAsync(gym, AccountRole.GymAdmin,
                TestInvites.Request("membership-invite", "recipient@example.invalid", role, studentId));
            Assert.NotNull(invited);
            accountId = invited.AccountId;
            var membership = Assert.Single(await db.GymMemberships.AsNoTracking().ToArrayAsync());
            Assert.Equal(accountId, membership.AccountId);
            Assert.Equal(gym, membership.GymId);
            Assert.Equal(role, membership.Role);
            Assert.False(membership.IsEnabled);
            revision = membership.Revision;
            var invitation = await db.ActivationInvitations.SingleAsync();
            var outbox = await db.ActivationOutbox.SingleAsync();
            token = invite.ServiceProvider.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("Static-X.ActivationDelivery.v1", invitation.Id.ToString("N")).Unprotect(outbox.ProtectedToken);
            var retry = await service.InviteAsync(gym, AccountRole.GymAdmin,
                TestInvites.Request("membership-invite", "recipient@example.invalid", role, studentId));
            Assert.Equal(accountId, retry!.AccountId);
            Assert.Equal(1, await db.GymMemberships.CountAsync());
            Assert.Equal(1, await db.ActivationOutbox.CountAsync());
        }
        using var client = app.Client();
        using var activated = await app.PostAsync(client, "/api/account/activation", new { token, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, activated.StatusCode);
        using var check = app.Factory.Services.CreateScope();
        var persisted = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var active = Assert.Single(await persisted.GymMemberships.AsNoTracking().ToArrayAsync());
        Assert.True(active.IsEnabled);
        Assert.Equal(role, active.Role);
        Assert.Equal(gym, active.GymId);
        Assert.NotEqual(revision, active.Revision);
        Assert.False(await persisted.GymMemberships.AnyAsync(m => m.GymId == otherGym));
        if (studentId != null)
        {
            var student = await persisted.Alumnos.SingleAsync();
            Assert.Equal(studentId, student.Id);
            Assert.Equal(accountId, student.AccountId);
            Assert.Equal("contact@example.invalid", student.Email);
        }
    }
}
