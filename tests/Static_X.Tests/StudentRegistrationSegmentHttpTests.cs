using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
    public async Task StudentRoster_RegisteredSegmentMovesTheSameFichaAfterActivationAndKeepsHistory()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        int fichaId, suspendedId, otherGymFicha;
        using (var seed = app.Factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var ficha = new Student { GymId = gym, FirstName = "Lucia", LastName = "Paz", IsActive = true, Email = "lucia@example.invalid" };
            // An ever-registered student stays in the registered segment while suspended.
            var accountId = Guid.NewGuid().ToString("N");
            db.Users.Add(new IdentityAccount { Id = accountId, UserName = accountId, Email = "SUSP@EXAMPLE.INVALID",
                NormalizedEmail = "SUSP@EXAMPLE.INVALID", IsEnabled = true, EmailConfirmed = true, PasswordHash = "fixture" });
            var suspended = new Student { GymId = gym, FirstName = "Sofia", LastName = "Suspendida", IsActive = true,
                Email = "susp@example.invalid", AccountId = accountId };
            db.GymMemberships.Add(new GymMembership { AccountId = accountId, GymId = gym, Role = AccountRole.Student, IsAccepted = true,
                IsEnabled = false, StudentAccessSuspended = true });
            var foreign = new Student { GymId = await app.CreateGymAsync(), FirstName = "Ajena", LastName = "Otra", IsActive = true,
                Email = "ajena@example.invalid" };
            db.Alumnos.AddRange(ficha, suspended, foreign);
            await db.SaveChangesAsync();
            (fichaId, suspendedId, otherGymFicha) = (ficha.Id, suspended.Id, foreign.Id);
            db.Set<StudentMovement>().Add(new StudentMovement { GymId = gym, StudentId = fichaId, Kind = StudentMovementKind.Registration,
                BusinessDate = new DateOnly(2026, 1, 5), OccurredAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }

        async Task<int[]> Segment(bool registered)
        {
            var page = await admin.GetFromJsonAsync<JsonElement>($"/api/students/roster?registered={(registered ? "true" : "false")}");
            return page.GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()).Order().ToArray();
        }

        Assert.Equal([fichaId], await Segment(false));
        Assert.Equal([suspendedId], await Segment(true));
        Assert.DoesNotContain(otherGymFicha, await Segment(false));

        using var invite = await app.PostAsync(admin, InvitationsRoute,
            TestInvites.Request("segment", "lucia@example.invalid", AccountRole.Student, fichaId));
        Assert.Equal(HttpStatusCode.OK, invite.StatusCode);
        var invited = (await invite.Content.ReadFromJsonAsync<AccountInvitationResponse>())!.AccountId;
        // A pending invitation is not a registration yet.
        Assert.Equal([fichaId], await Segment(false));

        var token = await InvitationTokenAsync(app, invited);
        using var anonymous = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(anonymous, "/api/account/activation",
            new { token, password = "CorrectPassword1!" })).StatusCode);

        Assert.Empty(await Segment(false));
        Assert.Equal(new[] { fichaId, suspendedId }.Order().ToArray(), await Segment(true));
        using var scope = app.Factory.Services.CreateScope();
        var check = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        Assert.Equal(1, await check.Alumnos.CountAsync(s => s.GymId == gym && s.Email == "lucia@example.invalid"));
        Assert.True(await check.Set<StudentMovement>().AnyAsync(m => m.StudentId == fichaId && m.Kind == StudentMovementKind.Registration));
    }

    [Theory]
    [InlineData("registered=maybe")]
    [InlineData("registered=true&registered=false")]
    public async Task StudentRoster_RejectsInvalidRegisteredSegment(string query)
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var admin = await InvitationActorAsync(app, gym);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/students/roster?{query}")).StatusCode);
    }
}

public sealed partial class StudentHttpTests
{
    [Fact]
    public async Task StudentRoster_TrainerSeesWholeGymSegmentsRegardlessOfAssignment()
    {
        await using var app = await TestApp.CreateAsync(rosterClock: new RosterClock(RosterNow));
        var gym = await app.GymAsync();
        using var trainer = await app.LoginAsync(gym, AccountRole.Trainer);
        int assignedFicha, assignedStudent, unassignedFicha;
        using (var seed = app.Factory.Services.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var trainerId = (await db.Users.SingleAsync(u => u.Email == $"staff-{gym}-Trainer@example.invalid")).Id;
            var ficha = RosterFicha(db, gym, "Ficha", "Asignada");
            var other = RosterFicha(db, gym, "Ficha", "Ajena");
            var accountId = Guid.NewGuid().ToString("N");
            db.Users.Add(new IdentityAccount { Id = accountId, UserName = accountId, Email = "REG@EXAMPLE.INVALID",
                NormalizedEmail = "REG@EXAMPLE.INVALID", IsEnabled = true, EmailConfirmed = true, PasswordHash = "fixture" });
            var registered = RosterFicha(db, gym, "Alumno", "Registrado", email: "reg@example.invalid");
            registered.AccountId = accountId;
            db.GymMemberships.Add(new GymMembership { AccountId = accountId, GymId = gym, Role = AccountRole.Student, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
            db.Add(new StudentTrainerAssignment { GymId = gym, StudentId = ficha.Id, TrainerAccountId = trainerId });
            db.Add(new StudentTrainerAssignment { GymId = gym, StudentId = registered.Id, TrainerAccountId = trainerId });
            await db.SaveChangesAsync();
            (assignedFicha, assignedStudent, unassignedFicha) = (ficha.Id, registered.Id, other.Id);
            Assert.NotEqual(other.Id, assignedFicha);
        }

        async Task<int[]> Segment(bool registered) => (await ReadRosterAsync(trainer, $"?registered={(registered ? "true" : "false")}"))
            .GetProperty("items").EnumerateArray().Select(row => row.GetProperty("id").GetInt32()).OrderBy(id => id).ToArray();
        Assert.Equal(new[] { assignedFicha, unassignedFicha }.Order().ToArray(), await Segment(false));
        Assert.Equal([assignedStudent], await Segment(true));
    }
}
