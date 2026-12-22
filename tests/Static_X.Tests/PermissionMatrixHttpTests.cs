using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BLL;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Static_X.API.Auth;
using Xunit;

namespace Static_X.Tests;

/// <summary>Keeps what the permission matrix promises and what the server allows in agreement for every trainer-reachable endpoint.</summary>
public sealed class PermissionMatrixHttpTests
{
    private const string Settings = "/api/reception/settings/warning";

    /// <summary>Every endpoint a trainer can reach, with the module and action it requires.</summary>
    private static readonly (HttpMethod Method, string Route, string Template, int Module, int Action)[] Endpoints =
    [
        (HttpMethod.Get, "/api/students/roster?page=1&pageSize=6&filter=all", "api/students/roster", 1, 1),
        (HttpMethod.Get, "/api/students/1", "api/students/{id:int}", 1, 1),
        (HttpMethod.Get, "/api/students/1/profile", "api/students/{id:int}/profile", 1, 1),
        (HttpMethod.Get, "/api/students/lookup?email=a@example.invalid", "api/students/lookup", 1, 1),
        (HttpMethod.Get, "/api/payments", "api/payments", 2, 1),
        (HttpMethod.Get, "/api/payments/summary", "api/payments/summary", 2, 1),
        (HttpMethod.Get, "/api/payments/prices", "api/payments/prices", 2, 1),
        (HttpMethod.Get, "/api/payments/students/1", "api/payments/students/{studentId:int}", 2, 1),
        (HttpMethod.Get, "/api/payments/99/receipt", "api/payments/{paymentId:long}/receipt", 2, 1),
        (HttpMethod.Post, "/api/payments/students/1/preview", "api/payments/students/{studentId:int}/preview", 2, 2),
        (HttpMethod.Post, "/api/payments/students/1", "api/payments/students/{studentId:int}", 2, 2),
        (HttpMethod.Get, "/api/reception/summary", "api/reception/summary", 3, 1),
        (HttpMethod.Get, "/api/reception/attempts", "api/reception/attempts", 3, 1),
        (HttpMethod.Get, "/api/reception/report?from=2026-11-15&to=2026-11-15", "api/reception/report", 3, 1),
        (HttpMethod.Get, Settings, "api/reception/settings/warning", 3, 1),
        (HttpMethod.Post, "/api/reception/students/99/attempts", "api/reception/students/{studentId:int}/attempts", 3, 2),
        (HttpMethod.Post, "/api/reception/dni/attempts", "api/reception/dni/attempts", 3, 2),
        (HttpMethod.Put, Settings, "api/reception/settings/warning", 3, 3),
        (HttpMethod.Get, "/api/students/1/routines", "api/students/{studentId:int}/routines", 4, 1),
        (HttpMethod.Get, "/api/students/1/routines/99", "api/students/{studentId:int}/routines/{routineId:int}", 4, 1),
        (HttpMethod.Post, "/api/students/1/routines", "api/students/{studentId:int}/routines", 4, 2),
        (HttpMethod.Put, "/api/students/1/routines/99", "api/students/{studentId:int}/routines/{routineId:int}", 4, 3),
        (HttpMethod.Delete, "/api/students/1/routines/99", "api/students/{studentId:int}/routines/{routineId:int}", 4, 4),
        (HttpMethod.Get, "/api/accounts/invitations?role=3", "api/accounts/invitations", 5, 1),
        (HttpMethod.Post, "/api/accounts/invitations", "api/accounts/invitations", 5, 2),
        (HttpMethod.Post, "/api/accounts/invitations/missing/resend?role=3", "api/accounts/invitations/{accountId}/resend", 5, 2),
        (HttpMethod.Post, "/api/accounts/invitations/missing/cancel?role=3", "api/accounts/invitations/{accountId}/cancel", 5, 4),
        (HttpMethod.Get, "/api/audit/payments", "api/audit/payments", 6, 1),
        (HttpMethod.Get, "/api/audit/students/1/trace", "api/audit/students/{studentId:int}/trace", 6, 1),
        (HttpMethod.Get, "/api/audit/sessions", "api/audit/sessions", 6, 1),
        (HttpMethod.Get, "/api/audit/events", "api/audit/events", 6, 1),
    ];

    /// <summary>Grants a group and compares its effective permissions and every endpoint against the expected concrete pairs.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("1:1", "1:1")]
    [InlineData("1:5", "1:1 1:5")]
    [InlineData("2:1", "2:1")]
    [InlineData("2:2", "2:1 2:2")]
    [InlineData("2:5", "2:1 2:2 2:5")]
    [InlineData("3:1", "1:1 3:1")]
    [InlineData("3:2", "1:1 3:1 3:2")]
    [InlineData("3:3", "1:1 3:1 3:3")]
    [InlineData("3:5", "1:1 3:1 3:2 3:3 3:5")]
    [InlineData("4:1", "1:1 4:1")]
    [InlineData("4:2", "1:1 4:1 4:2")]
    [InlineData("4:3", "1:1 4:1 4:3")]
    [InlineData("4:4", "1:1 4:1 4:4")]
    [InlineData("4:5", "1:1 4:1 4:2 4:3 4:4 4:5")]
    [InlineData("5:1", "1:1 5:1")]
    [InlineData("5:2", "1:1 5:1 5:2")]
    [InlineData("5:4", "1:1 5:1 5:4")]
    [InlineData("5:5", "1:1 5:1 5:2 5:4 5:5")]
    [InlineData("6:1", "6:1")]
    [InlineData("2:1 4:1 5:1", "1:1 2:1 4:1 5:1")]
    public async Task Group_AllowsExactlyTheEndpointsOfItsEffectivePermissions(string granted, string expected)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var groupId = await AssignGroupAsync(admin, granted);

        var effective = await trainer.GetFromJsonAsync<JsonElement>("/api/account/permissions");
        Assert.Equal(expected, Format(effective));
        // Implied permissions are computed: the stored group keeps only what the administrator chose.
        var groups = await admin.GetFromJsonAsync<JsonElement>("/api/permission-groups");
        Assert.Equal(granted, Format(groups.EnumerateArray().Single(group => group.GetProperty("id").GetInt32() == groupId).GetProperty("permissions")));

        var allowed = expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        foreach (var endpoint in Endpoints)
        {
            using var response = await SendAsync(trainer, endpoint.Method, endpoint.Route, null);
            var refused = response.StatusCode == HttpStatusCode.Forbidden;
            Assert.True(refused != allowed.Contains($"{endpoint.Module}:{endpoint.Action}"),
                $"{endpoint.Method} {endpoint.Route} answered {(int)response.StatusCode} for the group '{granted}'.");
        }
    }

    /// <summary>A gym administrator passes every permission check without any grant.</summary>
    [Fact]
    public async Task Administrator_IsNeverRefusedByAPermission()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        foreach (var endpoint in Endpoints)
        {
            using var response = await SendAsync(admin, endpoint.Method, endpoint.Route, null);
            Assert.True(response.StatusCode != HttpStatusCode.Forbidden, $"{endpoint.Method} {endpoint.Route} refused the administrator.");
        }
    }

    /// <summary>The endpoint table above and the catalog must both match the attributes really declared by the controllers.</summary>
    [Fact]
    public async Task EveryCatalogPermission_IsRequiredBySomeEndpoint_AndEveryProtectedEndpointIsCovered()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        var declared = app.Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .SelectMany(action => action.EndpointMetadata.OfType<RequirePermissionAttribute>().Select(required => (
                Method: action.EndpointMetadata.OfType<Microsoft.AspNetCore.Routing.HttpMethodMetadata>().Last().HttpMethods.Single(),
                Template: action.AttributeRouteInfo!.Template!, Module: required.Module.Value, Action: required.Action.Value)))
            .Distinct().ToArray();

        Assert.Equal(declared.Select(d => $"{d.Method} {d.Template} {d.Module}:{d.Action}").Order(StringComparer.Ordinal),
            Endpoints.Select(e => $"{e.Method.Method} {e.Template} {e.Module}:{e.Action}").Order(StringComparer.Ordinal));

        var unused = PermissionCatalog.Modules.SelectMany(module => module.Actions.Select(action => (module.Module, Action: action)))
            .Where(pair => pair.Action != PermissionAction.Full)
            .Where(pair => !declared.Any(d => d.Module == pair.Module.Value && d.Action == pair.Action.Value))
            .Select(pair => $"{pair.Module}:{pair.Action}");
        Assert.Empty(unused);
    }

    /// <summary>The catalog tells the web what each action implies, so the rules live in one place.</summary>
    [Fact]
    public async Task Catalog_ExposesImpliedPermissions()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        var catalog = await admin.GetFromJsonAsync<JsonElement>("/api/permission-groups/catalog");
        string Implied(int module, int action) => string.Join("|", catalog.EnumerateArray().Single(m => m.GetProperty("module").GetInt32() == module)
            .GetProperty("implications").EnumerateArray().Where(i => i.GetProperty("action").GetInt32() == action)
            .Select(i => Format(i.GetProperty("implies"))));
        Assert.Equal("1:1", Implied(3, 1));
        Assert.Equal("1:1 3:1", Implied(3, 2));
        Assert.Equal("1:1 4:1", Implied(4, 4));
        Assert.Equal("2:1", Implied(2, 2));
        Assert.Equal("", Implied(1, 1));
        Assert.Equal("", Implied(6, 1));
    }

    /// <summary>A trainer reads the reception of the selected gym only, under the live membership and its exact revision.</summary>
    [Fact]
    public async Task Trainer_ReadsAndConfiguresOnlyItsOwnGymReception()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        await AssignGroupAsync(admin, "3:5");
        var day = new DateOnly(2026, 11, 15);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.ReceptionAttempts.AddRange(
            new ReceptionAttempt { GymId = 1, StudentId = 1, BusinessDate = day, OccurredAt = app.Clock.Now, ActorId = "GymAdmin", Reason = ReceptionReason.PaidCoverage },
            new ReceptionAttempt { GymId = 2, StudentId = 2, BusinessDate = day, OccurredAt = app.Clock.Now, ActorId = "GymAdmin", Reason = ReceptionReason.PaidCoverage });
        await db.SaveChangesAsync();

        var history = await trainer.GetFromJsonAsync<JsonElement>("/api/reception/attempts?gymId=2");
        Assert.Equal("Ana Own", Assert.Single(history.GetProperty("items").EnumerateArray()).GetProperty("studentName").GetString());
        Assert.Equal(1, (await trainer.GetFromJsonAsync<JsonElement>("/api/reception/summary?gymId=2")).GetProperty("totalAttempts").GetInt32());
        Assert.Equal(1, (await trainer.GetFromJsonAsync<JsonElement>("/api/reception/report?from=2026-11-15&to=2026-11-15"))
            .GetProperty("totalAdmittedVisits").GetInt32());

        using (var withoutToken = await trainer.PutAsJsonAsync(Settings, new { warningDays = 2 }))
            Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
        using (var saved = await SendAsync(trainer, HttpMethod.Put, Settings, new { warningDays = 2 }))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(2, (await trainer.GetFromJsonAsync<JsonElement>(Settings)).GetProperty("warningDays").GetInt32());
        Assert.Equal(0, await db.Gimnasios.AsNoTracking().Where(gym => gym.Id == 2).Select(gym => gym.ReceptionWarningDays).SingleAsync());

        var service = scope.ServiceProvider.GetRequiredService<BLL.Services.Interfaces.IReceptionService>();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetSummaryAsync(1, AccountRole.Trainer, "Trainer", Guid.NewGuid(), default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ReadWarningDaysAsync(1, AccountRole.Trainer, "Trainer", Guid.NewGuid(), default));
        await db.GymMemberships.Where(m => m.AccountId == "Trainer").ExecuteUpdateAsync(change => change.SetProperty(m => m.Revision, Guid.NewGuid()));
        foreach (var route in new[] { "/api/reception/attempts", "/api/reception/summary", Settings })
            Assert.Equal(HttpStatusCode.Unauthorized, (await trainer.GetAsync(route)).StatusCode);
    }

    /// <summary>A blocked, unaccepted or student membership never reads reception data, even with its exact revision.</summary>
    [Theory]
    [InlineData("blocked")]
    [InlineData("pending")]
    [InlineData("disabled")]
    [InlineData("student")]
    [InlineData("gym")]
    public async Task ReceptionReads_RefuseMembershipsThatAreNotLiveStaff(string state)
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var membership = await db.GymMemberships.SingleAsync(m => m.AccountId == "Trainer");
        var service = scope.ServiceProvider.GetRequiredService<BLL.Services.Interfaces.IReceptionService>();
        Assert.Equal(0, (await service.GetSummaryAsync(1, AccountRole.Trainer, "Trainer", membership.Revision, default)).TotalAttempts);
        if (state == "blocked") membership.IsBlocked = true;
        else if (state == "pending") membership.IsAccepted = false;
        else if (state == "disabled") membership.IsEnabled = false;
        else if (state == "student") membership.Role = AccountRole.Student;
        else (await db.Gimnasios.SingleAsync(gym => gym.Id == 1)).IsEnabled = false;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GetSummaryAsync(1, AccountRole.Trainer, "Trainer", membership.Revision, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.SetWarningDaysAsync(1, AccountRole.Trainer, "Trainer", membership.Revision, new() { WarningDays = 1 }, default));
    }

    private static async Task<int> AssignGroupAsync(HttpClient admin, string grants)
    {
        var permissions = grants.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split(':'))
            .Select(pair => new { module = int.Parse(pair[0]), action = int.Parse(pair[1]) }).ToArray();
        using var created = await SendAsync(admin, HttpMethod.Post, "/api/permission-groups", new { name = "Grupo", permissions });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var assigned = await SendAsync(admin, HttpMethod.Put, "/api/gym-users/Trainer/permissions",
            new { groupIds = new[] { id }, permissions = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        return id;
    }

    private static string Format(JsonElement permissions) => string.Join(' ', permissions.EnumerateArray()
        .Select(p => $"{p.GetProperty("module").GetInt32()}:{p.GetProperty("action").GetInt32()}").Order(StringComparer.Ordinal));

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string route, object? body)
    {
        using var request = new HttpRequestMessage(method, route) { Content = body is null ? null : JsonContent.Create(body) };
        if (method != HttpMethod.Get)
            request.Headers.Add("X-CSRF-TOKEN", (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
