using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task DeleteUnlinkedFicha_HidesItWithoutRemovingHistory_AndRejectsLinkedStudent()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        var (registeredId, _, fichaId) = await SeedSegmentsAsync(app, gym, registeredFichaActive: true);
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();

        using var linkedRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/students/{registeredId}");
        linkedRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var linked = await admin.SendAsync(linkedRequest);
        Assert.Equal(HttpStatusCode.Conflict, linked.StatusCode);

        using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/students/{fichaId}");
        deleteRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var deleted = await admin.SendAsync(deleteRequest);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await FichaActiveAsync(app, fichaId));
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.True(await db.Set<StudentMovement>().AnyAsync(m => m.StudentId == fichaId));
        var visible = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?registered=false&activo=true");
        Assert.DoesNotContain(visible.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetInt32() == fichaId);
    }

    [Fact]
    public async Task RegisteredStudent_FichaCannotBeDeactivated_UnenrollSuspendsAccessAndReactivationRestores()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        var (registeredId, accountId, fichaId) = await SeedSegmentsAsync(app, gym, registeredFichaActive: true);

        using var refused = await InvitationPatchAsync(app, admin, registeredId, "deactivate");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("student_registered", problem.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await InvitationPatchAsync(app, admin, fichaId, "unenroll")).StatusCode);
        var initial = await MembershipAsync(app, gym, accountId);

        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "unenroll")).StatusCode);
        var suspended = await MembershipAsync(app, gym, accountId);
        Assert.True(suspended.StudentAccessSuspended);
        Assert.False(suspended.IsEnabled);
        Assert.NotEqual(initial.Revision, suspended.Revision);
        Assert.True(await FichaActiveAsync(app, registeredId));
        Assert.Equal(("AccessSuspended", true), await RosterStateAsync(admin, registeredId));

        // A repeated unenrollment is a no-op that preserves the membership revision.
        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "unenroll")).StatusCode);
        Assert.Equal(suspended.Revision, (await MembershipAsync(app, gym, accountId)).Revision);

        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "reactivate")).StatusCode);
        var restored = await MembershipAsync(app, gym, accountId);
        Assert.False(restored.StudentAccessSuspended);
        Assert.True(restored.IsEnabled);
        Assert.Equal(("Active", false), await RosterStateAsync(admin, registeredId));
    }

    [Fact]
    public async Task NeverRegisteredFicha_DeactivationIsUnchanged_AndLegacyInactiveRegisteredReadsAsUnenrolled()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        var (registeredId, _, fichaId) = await SeedSegmentsAsync(app, gym, registeredFichaActive: false);

        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, fichaId, "deactivate")).StatusCode);
        Assert.False(await FichaActiveAsync(app, fichaId));
        Assert.Equal("NoAccount", (await RosterStateAsync(admin, fichaId)).State);
        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, fichaId, "reactivate")).StatusCode);
        Assert.True(await FichaActiveAsync(app, fichaId));

        // Legacy data: a registered student whose ficha was deactivated before this rule never reads as an inactive ficha.
        Assert.Equal("AccessSuspended", (await RosterStateAsync(admin, registeredId)).State);
        var registered = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?registered=true&appAccessState=InactiveFicha");
        Assert.Equal(0, registered.GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "reactivate")).StatusCode);
        Assert.True(await FichaActiveAsync(app, registeredId));
        Assert.Equal("Active", (await RosterStateAsync(admin, registeredId)).State);
    }

    /// <summary>Seeds one accepted registered student and one never-registered ficha in the gym.</summary>
    private static async Task<(int Registered, string AccountId, int Ficha)> SeedSegmentsAsync(TestApp app, int gym, bool registeredFichaActive)
    {
        using var seed = app.Factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var accountId = Guid.NewGuid().ToString("N");
        db.Users.Add(new IdentityAccount { Id = accountId, UserName = accountId, Email = "ALUMNO@EXAMPLE.INVALID",
            NormalizedEmail = "ALUMNO@EXAMPLE.INVALID", IsEnabled = true, EmailConfirmed = true, PasswordHash = "fixture" });
        db.GymMemberships.Add(new GymMembership { AccountId = accountId, GymId = gym, Role = AccountRole.Student, IsAccepted = true,
            IsEnabled = true, Revision = Guid.NewGuid() });
        var registered = new Student { GymId = gym, FirstName = "Ana", LastName = "Alumna", IsActive = registeredFichaActive,
            Email = "alumno@example.invalid", AccountId = accountId };
        var ficha = new Student { GymId = gym, FirstName = "Beto", LastName = "Ficha", IsActive = true, Email = "ficha@example.invalid" };
        db.Alumnos.AddRange(registered, ficha);
        await db.SaveChangesAsync();
        return (registered.Id, accountId, ficha.Id);
    }

    private static async Task<GymMembership> MembershipAsync(TestApp app, int gym, string accountId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().GymMemberships.AsNoTracking()
            .SingleAsync(m => m.AccountId == accountId && m.GymId == gym);
    }

    private static async Task<bool> FichaActiveAsync(TestApp app, int studentId)
    {
        using var scope = app.Factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Alumnos.AsNoTracking().SingleAsync(s => s.Id == studentId)).IsActive;
    }

    private static async Task<(string State, bool Restorable)> RosterStateAsync(HttpClient admin, int studentId)
    {
        var page = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster");
        var row = page.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetInt32() == studentId);
        Assert.Equal(row.GetProperty("appAccessState").GetString() is "Active" or "AccessSuspended", row.GetProperty("registered").GetBoolean());
        return (row.GetProperty("appAccessState").GetString()!, row.GetProperty("accessRestorable").GetBoolean());
    }
}
