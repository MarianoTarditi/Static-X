using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using TestApp = Static_X.Tests.AccountHttpTests.TestApp;

namespace Static_X.Tests;

public sealed class AccessControlHttpTests
{
    private const string Password = "CorrectPassword1!";

    [Fact]
    public async Task Trainer_WithoutAssignments_UsesDefaultGroupWithPreviousAccess()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var trainer = await SignInAsync(app, gym, "trainer@example.invalid", AccountRole.Trainer);
        var permissions = await trainer.GetFromJsonAsync<JsonElement>("/api/account/permissions");
        // Full on five modules; reception now also offers reading its data and changing the warning rule.
        Assert.Equal(18, permissions.GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/reception/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/accounts/invitations?role=3")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/payments/prices")).StatusCode);
    }

    [Fact]
    public async Task Admin_AssignsRestrictedGroup_AndServerEnforcesItOnNextRequest()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var admin = await SignInAsync(app, gym, "admin@example.invalid", AccountRole.GymAdmin);
        using var trainer = await SignInAsync(app, gym, "trainer@example.invalid", AccountRole.Trainer);
        var trainerId = await AccountIdAsync(app, "trainer@example.invalid");

        var groups = await admin.GetFromJsonAsync<JsonElement>("/api/permission-groups");
        var defaultGroup = Assert.Single(groups.EnumerateArray());
        Assert.True(defaultGroup.GetProperty("isDefault").GetBoolean());
        Assert.Equal("Entrenadores", defaultGroup.GetProperty("name").GetString());

        using var created = await SendAsync(admin, HttpMethod.Post, "/api/permission-groups", new
        {
            name = "Solo rutinas",
            permissions = new[] { new { module = 1, action = 1 }, new { module = 4, action = 5 } }
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var groupId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        using var assigned = await SendAsync(admin, HttpMethod.Put, $"/api/gym-users/{trainerId}/permissions",
            new { groupIds = new[] { groupId }, permissions = new[] { new { module = 5, action = 1 } } });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync("/api/payments/prices")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await trainer.GetAsync("/api/accounts/invitations?role=3")).StatusCode);
        var effective = await trainer.GetFromJsonAsync<JsonElement>("/api/account/permissions");
        var pairs = effective.EnumerateArray().Select(p => (p.GetProperty("module").GetInt32(), p.GetProperty("action").GetInt32())).ToArray();
        Assert.Contains((4, 3), pairs);
        Assert.Contains((5, 1), pairs);
        Assert.DoesNotContain(pairs, p => p.Item1 == 2);

        var staff = await admin.GetFromJsonAsync<JsonElement>("/api/gym-users");
        var row = staff.EnumerateArray().Single(s => s.GetProperty("accountId").GetString() == trainerId);
        Assert.Equal(new[] { groupId }, row.GetProperty("groupIds").EnumerateArray().Select(g => g.GetInt32()));
        Assert.False(row.GetProperty("usesDefaultGroup").GetBoolean());
        Assert.True(staff.EnumerateArray().Single(s => s.GetProperty("role").GetInt32() == 1).GetProperty("isSelf").GetBoolean());

        // The group cannot be deleted while it has members, so no permission disappears implicitly.
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Delete, $"/api/permission-groups/{groupId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Delete,
            $"/api/permission-groups/{defaultGroup.GetProperty("id").GetInt32()}", null)).StatusCode);
    }

    [Fact]
    public async Task Groups_RejectDuplicateNamesAndActionsThatDoNotApply()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var admin = await SignInAsync(app, gym, "admin@example.invalid", AccountRole.GymAdmin);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(admin, HttpMethod.Post, "/api/permission-groups",
            new { name = "Recepción", permissions = new[] { new { module = 3, action = 2 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Post, "/api/permission-groups",
            new { name = "Recepción", permissions = Array.Empty<object>() })).StatusCode);
        // Trainers never create student fichas, so that action does not exist for the module.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(admin, HttpMethod.Post, "/api/permission-groups",
            new { name = "Inválido", permissions = new[] { new { module = 1, action = 2 } } })).StatusCode);
        using var created = await SendAsync(admin, HttpMethod.Post, "/api/permission-groups", new { name = "Vacío", permissions = Array.Empty<object>() });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var renamed = await SendAsync(admin, HttpMethod.Put, $"/api/permission-groups/{id}",
            new { name = "Pagos", permissions = new[] { new { module = 2, action = 5 } } });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal("Pagos", (await renamed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Delete, $"/api/permission-groups/{id}", null)).StatusCode);
    }

    [Fact]
    public async Task StaffBlocking_RefusesSelf_AndBlockedTrainerLosesAccess()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var admin = await SignInAsync(app, gym, "admin@example.invalid", AccountRole.GymAdmin);
        using var trainer = await SignInAsync(app, gym, "trainer@example.invalid", AccountRole.Trainer);
        var adminId = await AccountIdAsync(app, "admin@example.invalid");
        var trainerId = await AccountIdAsync(app, "trainer@example.invalid");
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(admin, HttpMethod.Patch, $"/api/gym-users/{adminId}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Patch, $"/api/gym-users/{trainerId}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await trainer.GetAsync("/api/accounts/invitations?role=3")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Patch, $"/api/gym-users/{trainerId}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(admin, HttpMethod.Patch, "/api/gym-users/missing/block", null)).StatusCode);
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("pending")]
    [InlineData("person")]
    public async Task InactiveStaff_IsNotListedNorAssignable(string state)
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var admin = await SignInAsync(app, gym, "admin@example.invalid", AccountRole.GymAdmin);
        using var trainer = await SignInAsync(app, gym, "trainer@example.invalid", AccountRole.Trainer);
        var trainerId = await AccountIdAsync(app, "trainer@example.invalid");
        Assert.Equal(2, (await admin.GetFromJsonAsync<JsonElement>("/api/gym-users")).GetArrayLength());
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = await db.GymMemberships.SingleAsync(m => m.GymId == gym && m.AccountId == trainerId);
            if (state == "person") (await db.Users.SingleAsync(u => u.Id == trainerId)).IsEnabled = false;
            else
            {
                membership.IsEnabled = false;
                membership.IsBlocked = state == "blocked";
                membership.IsAccepted = state != "pending";
            }
            await db.SaveChangesAsync();
        }
        var row = Assert.Single((await admin.GetFromJsonAsync<JsonElement>("/api/gym-users")).EnumerateArray());
        Assert.True(row.GetProperty("isSelf").GetBoolean());
        using var assigned = await SendAsync(admin, HttpMethod.Put, $"/api/gym-users/{trainerId}/permissions",
            new { groupIds = Array.Empty<int>(), permissions = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.NotFound, assigned.StatusCode);
    }

    [Fact]
    public async Task StaffBlocking_CanBlockAnotherAdministratorButNotLeaveTheGymWithout()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var admin = await SignInAsync(app, gym, "admin@example.invalid", AccountRole.GymAdmin);
        using var other = await SignInAsync(app, gym, "other@example.invalid", AccountRole.GymAdmin);
        var otherId = await AccountIdAsync(app, "other@example.invalid");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Patch, $"/api/gym-users/{otherId}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/gym-users")).StatusCode);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            Assert.Equal(1, await db.GymMemberships.CountAsync(m => m.GymId == gym && m.Role == AccountRole.GymAdmin && m.IsEnabled));
        }
    }

    [Theory]
    [InlineData("/api/gym-users")]
    [InlineData("/api/permission-groups")]
    [InlineData("/api/platform/users")]
    public async Task TrainersCannotReachAdministration(string route)
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        using var trainer = await SignInAsync(app, gym, "trainer@example.invalid", AccountRole.Trainer);
        Assert.Equal(HttpStatusCode.Forbidden, (await trainer.GetAsync(route)).StatusCode);
    }

    [Fact]
    public async Task PlatformUsers_ListBlockAndAdministratorRules()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var actorId = await app.CreateGlobalAsync("root@example.invalid", Password);
        var secondId = await app.CreateGlobalAsync("second@example.invalid", Password);
        await app.CreateAccountAsync(gym, "member@example.invalid", Password, true, AccountRole.GymAdmin);
        var memberId = await AccountIdAsync(app, "member@example.invalid");
        var loneId = await CreatePersonAsync(app, "lone@example.invalid");
        using var root = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(root, null, "root@example.invalid", Password)).StatusCode);
        using var second = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(second, null, "second@example.invalid", Password)).StatusCode);

        var page = await root.GetFromJsonAsync<JsonElement>("/api/platform/users?search=member");
        var member = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("Test gym", Assert.Single(member.GetProperty("memberships").EnumerateArray()).GetProperty("gymName").GetString());
        Assert.Equal(4, (await root.GetFromJsonAsync<JsonElement>("/api/platform/users")).GetProperty("totalCount").GetInt32());

        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{actorId}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{actorId}/platform-admin/revoke", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{memberId}/platform-admin/grant", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{loneId}/platform-admin/grant", null)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{secondId}/block", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/platform/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(app.Client(), gym, "member@example.invalid", Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{memberId}/block", null)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await app.LoginAsync(app.Client(), gym, "member@example.invalid", Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(root, HttpMethod.Patch, $"/api/platform/users/{memberId}/unblock", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(app.Client(), gym, "member@example.invalid", Password)).StatusCode);
    }

    private static async Task<HttpClient> SignInAsync(TestApp app, int gym, string email, AccountRole role)
    {
        await app.CreateAccountAsync(gym, email, Password, true, role);
        var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, gym, email, Password)).StatusCode);
        return client;
    }

    private static async Task<string> AccountIdAsync(TestApp app, string email)
    {
        using var scope = app.Factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Users.SingleAsync(u => u.Email == email)).Id;
    }

    private static async Task<string> CreatePersonAsync(TestApp app, string email)
    {
        using var scope = app.Factory.Services.CreateScope();
        var user = new IdentityAccount
        {
            Id = Guid.NewGuid().ToString("N"),
            UserName = Guid.NewGuid().ToString("N"),
            Email = email,
            EmailConfirmed = true,
            LockoutEnabled = true
        };
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<IdentityAccount>>().CreateAsync(user, Password)).Succeeded);
        return user.Id;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, object? body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(method, route) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }
}
