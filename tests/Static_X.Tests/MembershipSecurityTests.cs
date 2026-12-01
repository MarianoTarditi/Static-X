using DAL;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class MembershipSecurityTests
{
    [Fact]
    public async Task PersonPasswordChange_MaximumOpaquePersonIdWorksWithoutMemberships()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var personId = new string('a', 450);
        string stamp;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var identity = new IdentityAccount
            {
                Id = personId,
                UserName = Guid.NewGuid().ToString("N"),
                Email = "maximum-id@example.invalid",
                GymId = gym,
                Role = AccountRole.Trainer,
                EmailConfirmed = true
            };
            var users = arrange.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
            Assert.True((await users.CreateAsync(identity, "CorrectPassword1!")).Succeeded);
            stamp = identity.SecurityStamp!;
        }
        using (var change = app.Factory.Services.CreateScope())
            Assert.True(await change.ServiceProvider.GetRequiredService<IAccountService>().ChangePasswordAsync(personId,
                new ChangePasswordRequest { CurrentPassword = "CorrectPassword1!", NewPassword = "NewPassword2!" }));
        using var check = app.Factory.Services.CreateScope();
        var db = check.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await db.GymMemberships.ToArrayAsync());
        var persisted = await db.Users.SingleAsync();
        Assert.Equal(personId, persisted.Id);
        Assert.True(stamp != persisted.SecurityStamp, "The valid maximum-length person ID must receive a new credential stamp.");
        Assert.True(await check.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>().CheckPasswordAsync(persisted, "NewPassword2!"));
    }

    [Fact]
    public async Task PersonPasswordChange_UsesTrustedPersonWithoutTenantSelectionAndPreservesMembershipRevocations()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var firstGym = await app.CreateGymAsync();
        var secondGym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(firstGym, "password@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        var other = await app.CreateAccountAsync(secondGym, "other@example.invalid", "OtherPassword1!", true, AccountRole.Trainer);
        var firstRevision = Guid.NewGuid();
        var secondRevision = Guid.NewGuid();
        string originalStamp;
        string originalOtherStamp;
        using (var arrange = app.Factory.Services.CreateScope())
        {
            var db = arrange.ServiceProvider.GetRequiredService<StaticXDbContext>();
            originalStamp = (await db.Users.SingleAsync(u => u.Id == person.Id)).SecurityStamp!;
            originalOtherStamp = (await db.Users.SingleAsync(u => u.Id == other.Id)).SecurityStamp!;
            var firstMembership = await db.GymMemberships.SingleAsync(m => m.AccountId == person.Id && m.GymId == firstGym);
            firstMembership.IsEnabled = false;
            firstMembership.Revision = firstRevision;
            db.GymMemberships.Add(
                new GymMembership
                {
                    AccountId = person.Id,
                    GymId = secondGym,
                    Role = AccountRole.Student,
                    IsEnabled = false,
                    StudentAccessSuspended = true,
                    Revision = secondRevision
                });
            await db.SaveChangesAsync();
        }
        await MembershipSessionHttpTests.SetGymEnabledAsync(app, firstGym, false);
        using (var change = app.Factory.Services.CreateScope())
        {
            var service = change.ServiceProvider.GetRequiredService<IAccountService>();
            Assert.True(await service.ChangePasswordAsync(person.Id, new ChangePasswordRequest
            { CurrentPassword = "CorrectPassword1!", NewPassword = "NewPassword2!" }));
        }
        using var verify = app.Factory.Services.CreateScope();
        var persisted = verify.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var identity = await persisted.Users.SingleAsync(u => u.Id == person.Id);
        var users = verify.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>();
        Assert.True(originalStamp != identity.SecurityStamp, "The person stamp must revoke every old session without changing memberships.");
        Assert.True(await users.CheckPasswordAsync(identity, "NewPassword2!"));
        Assert.False(await users.CheckPasswordAsync(identity, "CorrectPassword1!"));
        var otherIdentity = await persisted.Users.SingleAsync(u => u.Id == other.Id);
        Assert.True(originalOtherStamp == otherIdentity.SecurityStamp, "Another person's credentials must remain unchanged.");
        Assert.True(await users.CheckPasswordAsync(otherIdentity, "OtherPassword1!"));
        var memberships = await persisted.GymMemberships.Where(m => m.AccountId == person.Id).OrderBy(m => m.GymId).ToArrayAsync();
        Assert.Equal(2, memberships.Length);
        Assert.False(memberships[0].IsEnabled);
        Assert.Equal(firstRevision, memberships[0].Revision);
        Assert.False(memberships[1].IsEnabled);
        Assert.True(memberships[1].StudentAccessSuspended);
        Assert.Equal(secondRevision, memberships[1].Revision);
        Assert.False((await persisted.Gimnasios.SingleAsync(g => g.Id == firstGym)).IsEnabled);
    }

    [Fact]
    public async Task SuspendedGym_RefusesRoutinePublicationAtPersistedWriteBoundary()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var actor = await app.CreateAccountAsync(gym, "routine@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        await MembershipSessionHttpTests.SetGymEnabledAsync(app, gym, false);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var student = new Student { GymId = gym, FirstName = "Routine", LastName = "Target", Email = "target@example.invalid" };
        db.Alumnos.Add(student);
        await db.SaveChangesAsync();
        var repository = scope.ServiceProvider.GetRequiredService<IRoutineRepository>();
        var result = await repository.PublishAsync(gym, actor.Id, new StudentRoutine { StudentId = student.Id }, null, default);
        Assert.Equal(RoutineWriteOutcome.Forbidden, result.Outcome);
        Assert.Equal(0, await db.StudentRoutines.CountAsync());
        Assert.Equal(1, await db.Alumnos.CountAsync());
    }

    [Theory]
    [InlineData("begin")]
    [InlineData("publish")]
    [InlineData("delete")]
    public async Task SuspendedGym_RefusesEveryVideoWriteBeforeMutatingStorageMetadata(string operation)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var actor = await app.CreateAccountAsync(gym, "video@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IVideoLibraryRepository>();
        var now = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
        var key = $"video/{gym}/11111111111111111111111111111111";
        var video = new LibraryVideo
        {
            Id = Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Title = "Existing video",
            Category = "exercise",
            ObjectKey = key,
            Length = 1024,
            CreatedAt = now
        };
        Guid? revision = null;
        if (operation != "begin") await repository.BeginUploadAsync(gym, actor.Id, key, now.AddMinutes(5), default);
        if (operation == "delete") revision = (await repository.PublishAsync(gym, actor.Id, video, null, now, default)).Revision;
        await MembershipSessionHttpTests.SetGymEnabledAsync(app, gym, false);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
        {
            if (operation == "begin") await repository.BeginUploadAsync(gym, actor.Id, key, now.AddMinutes(5), default);
            else if (operation == "publish") await repository.PublishAsync(gym, actor.Id, video, null, now, default);
            else await repository.DeleteAsync(gym, actor.Id, video.Id, revision!.Value, now, default);
        });
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(operation == "begin" ? 0 : 1, await db.Set<VideoObject>().CountAsync());
        Assert.Equal(operation == "delete" ? 1 : 0, await db.Set<LibraryVideo>().CountAsync());
        if (operation != "begin")
            Assert.Equal(operation == "delete" ? "Active" : "Pending", (await db.Set<VideoObject>().AsNoTracking().SingleAsync()).State);
        if (operation == "delete")
            Assert.Equal(revision, (await db.Set<LibraryVideo>().AsNoTracking().SingleAsync()).Revision);
    }
}
