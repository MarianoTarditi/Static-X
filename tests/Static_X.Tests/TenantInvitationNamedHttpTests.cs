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
    public async Task NewStudentInvite_CreatesFichaPendingMembershipRequestAndOutboxAtomically()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        using var response = await app.PostAsync(actor, InvitationsRoute, new
        { key = "new-ficha", email = "nuevo@example.invalid", role = 3, firstName = " Ana ", lastName = "Pérez" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var accountId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accountId").GetString();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var student = await db.Alumnos.SingleAsync();
        Assert.Equal((gym, "Ana", "Pérez", "NUEVO@EXAMPLE.INVALID", accountId, true),
            (student.GymId, student.FirstName, student.LastName, student.Email, student.AccountId, student.IsActive));
        Assert.Equal(student.Id, (await db.TenantInvitationRequests.SingleAsync()).StudentId);
        Assert.Single(await db.ActivationOutbox.ToListAsync());
        Assert.Single(await db.Set<StudentMovement>().Where(m => m.Kind == StudentMovementKind.Registration).ToListAsync());
        var membership = await db.GymMemberships.SingleAsync(m => m.AccountId == accountId);
        Assert.Equal((AccountRole.Student, false), (membership.Role, membership.IsAccepted));

        using var retry = await app.PostAsync(actor, InvitationsRoute, new
        { key = "new-ficha", email = "nuevo@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez" });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Single(await db.Alumnos.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task NewStudentInvite_DuplicateFichaEmail_ReturnsCodedConflictWithoutWrites()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        await InvitationStudentAsync(app, gym, email: "CONTACT@EXAMPLE.INVALID");
        using var actor = await InvitationActorAsync(app, gym);
        using var response = await app.PostAsync(actor, InvitationsRoute, new
        { key = "dup", email = "contact@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("urn:static-x:student-email-conflict", body.GetProperty("type").GetString());
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Single(await db.Alumnos.ToListAsync());
        Assert.Single(await db.Users.ToListAsync());
        Assert.Empty(await db.TenantInvitationRequests.ToListAsync());
        Assert.Empty(await db.ActivationOutbox.ToListAsync());
    }

    [Fact]
    public async Task NewStudentInvite_ByTrainer_IsForbiddenBecauseOnlyGymAdminsCreateFichas()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, "trainer@example.invalid", "CorrectPassword1!", true, AccountRole.Trainer);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, "trainer@example.invalid", "CorrectPassword1!")).StatusCode);
        using var response = await app.PostAsync(client, InvitationsRoute, new
        { key = "trainer-new", email = "nuevo@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Alumnos.ToListAsync());
    }

    [Fact]
    public async Task NewStudentInvite_CommitFailure_RollsBackFichaAndInvitation()
    {
        var interceptor = new TenantCommitFailure();
        await using var app = await TestApp.CreateAsync(activation: true, tenantCommitInterceptor: interceptor);
        var gym = await app.CreateGymAsync();
        interceptor.Fail = false;
        using var actor = await InvitationActorAsync(app, gym);
        interceptor.Fail = true;
        using var response = await app.PostAsync(actor, InvitationsRoute, new
        { key = "rollback", email = "nuevo@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        interceptor.Fail = false;
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Empty(await db.Alumnos.ToListAsync());
        Assert.Empty(await db.Set<StudentMovement>().ToListAsync());
        Assert.Single(await db.Users.ToListAsync());
        Assert.Empty(await db.TenantInvitationRequests.ToListAsync());
        Assert.Empty(await db.ActivationOutbox.ToListAsync());
    }

    [Theory]
    [InlineData(null, "Pérez")]
    [InlineData("Ana", null)]
    [InlineData(" ", "Pérez")]
    public async Task TrainerInvite_RequiresFirstAndLastName(string? firstName, string? lastName)
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        using var response = await app.PostAsync(actor, InvitationsRoute, new
        { key = "trainer", email = "coach@example.invalid", role = 2, firstName, lastName });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var scope = app.Factory.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().TenantInvitationRequests.ToListAsync());
    }

    [Fact]
    public async Task TrainerInvite_PersistsNameAndListsItWithTrainers()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);
        using var response = await app.PostAsync(actor, InvitationsRoute, new
        { key = "trainer", email = "coach@example.invalid", role = 2, firstName = "Laura", lastName = "Gómez" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var list = await actor.GetFromJsonAsync<JsonElement>("/api/trainers");
        var item = list.GetProperty("items").EnumerateArray().Single();
        Assert.Equal(("Laura", "Gómez", "coach@example.invalid"),
            (item.GetProperty("firstName").GetString(), item.GetProperty("lastName").GetString(), item.GetProperty("email").GetString()));
    }
}
