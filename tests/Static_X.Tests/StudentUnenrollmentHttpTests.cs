using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using DAL.Repositories.Implementation;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task DeleteUnlinkedFicha_HidesItEverywhereWithoutRemovingHistory_AndRejectsLinkedStudent()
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
        Assert.Equal("student_account_linked", (await linked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/students/{fichaId}");
        deleteRequest.Headers.Add("X-CSRF-TOKEN", token);
        using var deleted = await admin.SendAsync(deleteRequest);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(await FichaActiveAsync(app, fichaId));
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            // Logical deletion: the row and its movements stay in the database.
            var row = await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == fichaId);
            Assert.NotNull(row.DeletedAt);
            Assert.True(await db.Set<StudentMovement>().AnyAsync(m => m.StudentId == fichaId));
            // Dashboard counts ignore the deleted ficha: only the registered student remains.
            var counts = await new DashboardRepository(db).GetStudentCountsAsync(gym, CancellationToken.None);
            Assert.Equal(1, counts.Total);
            // The email of a deleted ficha can be used again for a corrected ficha.
            db.Alumnos.Add(new Student { GymId = gym, FirstName = "Beto", LastName = "Corregido", Email = row.Email });
            await db.SaveChangesAsync();
        }
        foreach (var query in new[] { "/api/students/roster", "/api/students/roster?activo=false", "/api/students/roster?registered=false&activo=true",
            "/api/students/roster?page=1&pageSize=100", "/api/students/roster?page=1&pageSize=100&activo=false", "/api/payments?pageSize=100" })
        {
            var page = await admin.GetFromJsonAsync<JsonElement>(query);
            Assert.DoesNotContain(page.GetProperty("items").EnumerateArray(), item =>
                (item.TryGetProperty("id", out var id) ? id : item.GetProperty("studentId")).GetInt32() == fichaId);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/students/{fichaId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InvitationPatchAsync(app, admin, fichaId, "reactivate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await InvitationPatchAsync(app, admin, fichaId, "deactivate")).StatusCode);
        using var again = new HttpRequestMessage(HttpMethod.Delete, $"/api/students/{fichaId}");
        again.Headers.Add("X-CSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.SendAsync(again)).StatusCode);
    }

    [Fact]
    public async Task InactiveAccountFreeFicha_CanStillBeDeleted()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        var (_, _, fichaId) = await SeedSegmentsAsync(app, gym, registeredFichaActive: true);
        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, fichaId, "deactivate")).StatusCode);
        var token = (await admin.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/students/{fichaId}");
        request.Headers.Add("X-CSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendAsync(request)).StatusCode);
        var inactive = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?registered=false&activo=false");
        Assert.Equal(0, inactive.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task RegisteredStudent_FichaCannotBeDeactivated_UnenrollDeactivatesFichaAndReactivationRestoresBoth()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        var (registeredId, accountId, fichaId) = await SeedSegmentsAsync(app, gym, registeredFichaActive: true);

        using var refused = await InvitationPatchAsync(app, admin, registeredId, "deactivate");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("student_registered", problem.GetProperty("code").GetString());
        Assert.Equal("El alumno ya está registrado: no podés desactivar su ficha. Dalo de baja como alumno.", problem.GetProperty("title").GetString());
        Assert.True(await FichaActiveAsync(app, registeredId));
        Assert.Equal(HttpStatusCode.Conflict, (await InvitationPatchAsync(app, admin, fichaId, "unenroll")).StatusCode);
        var initial = await MembershipAsync(app, gym, accountId);

        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "unenroll")).StatusCode);
        var suspended = await MembershipAsync(app, gym, accountId);
        Assert.True(suspended.StudentAccessSuspended);
        Assert.False(suspended.IsEnabled);
        Assert.NotEqual(initial.Revision, suspended.Revision);
        // Unenrollment deactivates the ficha in the same transaction.
        Assert.False(await FichaActiveAsync(app, registeredId));
        Assert.Equal(("AccessSuspended", true), await RosterStateAsync(admin, registeredId));
        var inactiveStudents = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?registered=true&activo=false");
        Assert.Contains(inactiveStudents.GetProperty("items").EnumerateArray(), item => item.GetProperty("id").GetInt32() == registeredId);

        // A repeated unenrollment is a no-op that preserves the membership revision.
        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "unenroll")).StatusCode);
        Assert.Equal(suspended.Revision, (await MembershipAsync(app, gym, accountId)).Revision);

        Assert.Equal(HttpStatusCode.OK, (await InvitationPatchAsync(app, admin, registeredId, "reactivate")).StatusCode);
        var restored = await MembershipAsync(app, gym, accountId);
        Assert.False(restored.StudentAccessSuspended);
        Assert.True(restored.IsEnabled);
        Assert.True(await FichaActiveAsync(app, registeredId));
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
