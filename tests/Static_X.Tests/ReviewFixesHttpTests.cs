using System.Net;
using System.Text.Json;
using System.Net.Http.Json;
using BLL.DTOs.Activations;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task TenantInvite_Trainer_InvitesAnySameGymFichaButNotOtherGyms()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        var assigned = await InvitationStudentAsync(app, gym, email: "assigned@example.invalid");
        var unassigned = await InvitationStudentAsync(app, gym, email: "unassigned@example.invalid");
        var foreign = await InvitationStudentAsync(app, otherGym, email: "foreign@example.invalid");
        var trainer = await app.CreateAccountAsync(gym, "trainer@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        await AssignInvitationStudentAsync(app, gym, assigned, trainer.Id);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, "trainer@example.invalid", "CorrectPassword1!")).StatusCode);

        using var ok = await app.PostAsync(client, InvitationsRoute, TestInvites.Request("assigned", "assigned@example.invalid", AccountRole.Student, assigned));
        using var unassignedOk = await app.PostAsync(client, InvitationsRoute, TestInvites.Request("unassigned", "unassigned@example.invalid", AccountRole.Student, unassigned));
        using var hidden = await app.PostAsync(client, InvitationsRoute, TestInvites.Request("foreign", "foreign@example.invalid", AccountRole.Student, foreign));
        using var create = await app.PostAsync(client, InvitationsRoute,
            new InviteAccountRequest("new", "new@example.invalid", AccountRole.Student, null, "Ana", "Pérez"));
        using var preview = await app.PostAsync(client, InvitationsRoute + "/students/bulk/preview", new { studentIds = new[] { assigned } });

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unassignedOk.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(new[] { assigned, unassigned }, (await db.TenantInvitationRequests.Select(r => r.StudentId).ToListAsync()).OrderBy(id => id).Cast<int>().ToArray());
        Assert.NotNull((await db.Alumnos.SingleAsync(s => s.Id == unassigned)).AccountId);
        Assert.Null((await db.Alumnos.SingleAsync(s => s.Id == foreign)).AccountId);
        Assert.Equal(3, await db.Alumnos.CountAsync());
    }

    [Fact]
    public async Task TenantInvite_ConcurrentFichaEmailInsert_Returns409InsteadOf500()
    {
        var interceptor = new DuplicateFichaEmailBeforeSave();
        await using var app = await TestApp.CreateAsync(activation: true, tenantSaveInterceptor: interceptor);
        var gym = await app.CreateGymAsync();
        await InvitationStudentAsync(app, gym, email: "OTHER@EXAMPLE.INVALID");
        using var actor = await InvitationActorAsync(app, gym);
        interceptor.Armed = true;
        using var response = await app.PostAsync(actor, InvitationsRoute,
            new InviteAccountRequest("race", "race@example.invalid", AccountRole.Student, null, "Ana", "Pérez"));
        Assert.True(interceptor.Applied, $"{response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("urn:static-x:student-email-conflict", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await db.TenantInvitationRequests.ToListAsync());
        Assert.Empty(await db.ActivationInvitations.ToListAsync());
    }

    [Fact]
    public async Task ResetPassword_PolicyRejection_ReturnsDistinctProblemAndKeepsLinkUsable()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        await app.CreateGlobalAsync("policy@example.invalid", "CorrectPassword1!");
        using var anonymous = app.Client();
        var token = await RecoveryLinkAsync(app, anonymous, "policy@example.invalid", null);

        using var weak = await app.PostAsync(anonymous, "/api/account/reset-password", new { token, newPassword = "weakpassword" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("urn:static-x:password-rejected", (await weak.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        using var invalid = await app.PostAsync(anonymous, "/api/account/reset-password", new { token = "invalid", newPassword = "weakpassword" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.False((await invalid.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("type", out var type) &&
            type.GetString() == "urn:static-x:password-rejected");

        using var strong = await app.PostAsync(anonymous, "/api/account/reset-password", new { token, newPassword = "NewPassword2!" });
        Assert.Equal(HttpStatusCode.NoContent, strong.StatusCode);
    }

    [Fact]
    public async Task Activation_PolicyRejection_ReturnsDistinctProblemAndKeepsInvitationUsable()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        using var invited = await app.PostAsync(actor, InvitationsRoute, TestInvites.Request("policy", "policy@example.invalid", AccountRole.Trainer));
        Assert.Equal(HttpStatusCode.OK, invited.StatusCode);
        var token = await InvitationTokenAsync(app, (await invited.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accountId").GetString()!);
        using var anonymous = app.Client();

        using var weak = await app.PostAsync(anonymous, "/api/account/activation", new { token, password = "weakpassword" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Equal("urn:static-x:password-rejected", (await weak.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        using var strong = await app.PostAsync(anonymous, "/api/account/activation", new { token, password = "CorrectPassword1!" });
        Assert.Equal(HttpStatusCode.OK, strong.StatusCode);
    }

    private static async Task AssignInvitationStudentAsync(TestApp app, int gym, int studentId, string trainerId)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Add(new StudentTrainerAssignment { GymId = gym, StudentId = studentId, TrainerAccountId = trainerId });
        await db.SaveChangesAsync();
    }

    /// <summary>Simulates a concurrent writer taking the ficha email between the pre-check and the insert.</summary>
    private sealed class DuplicateFichaEmailBeforeSave : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Armed { get; set; }
        public bool Applied { get; private set; }
        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            if (Armed && !Applied && db.ChangeTracker.Entries<Student>().Any(e => e.State == EntityState.Added))
            {
                Applied = true;
                Assert.Equal(1, await db.Set<Student>().Where(s => s.Email == "OTHER@EXAMPLE.INVALID")
                    .ExecuteUpdateAsync(s => s.SetProperty(s => s.Email, "RACE@EXAMPLE.INVALID"), cancellationToken));
            }
            return result;
        }
    }
}
