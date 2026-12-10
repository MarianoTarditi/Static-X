using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class GymPlanHttpTests
{
    private const string Catalog = "/api/gym/settings/plans";
    private const string Assignment = "/api/students/1/plan";

    [Fact]
    public async Task Archive_RetainsExistingAssignment_AndBlocksNewAssignments()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        Assert.Equal(JsonValueKind.Null, (await admin.GetFromJsonAsync<JsonElement>(Assignment)).GetProperty("plan").ValueKind);
        using var created = await app.PostAsync(admin, Catalog, new { name = "  Open gym  " });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var plan = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = plan.GetProperty("id").GetInt64();
        Assert.Equal("Open gym", plan.GetProperty("name").GetString());
        Assert.EndsWith($"{Catalog}/{id}", created.Headers.Location?.ToString());

        Assert.Equal(HttpStatusCode.OK, await SendAsync(admin, HttpMethod.Put, $"{Catalog}/{id}", new { name = "Updated plan" }));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(admin, HttpMethod.Put, $"{Assignment}/{id}"));
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(admin, HttpMethod.Delete, $"{Catalog}/{id}"));
        Assert.Empty(await admin.GetFromJsonAsync<JsonElement[]>(Catalog) ?? []);
        Assert.Equal(id, Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>(Catalog + "?includeArchived=true") ?? []).GetProperty("id").GetInt64());
        var assigned = (await admin.GetFromJsonAsync<JsonElement>(Assignment)).GetProperty("plan");
        Assert.Equal(id, assigned.GetProperty("id").GetInt64());
        Assert.Equal("Updated plan", assigned.GetProperty("name").GetString());
        Assert.NotEqual(JsonValueKind.Null, assigned.GetProperty("archivedAt").ValueKind);
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(admin, HttpMethod.Put, $"{Assignment}/{id}"));

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(admin, HttpMethod.Delete, Assignment));
        Assert.Equal(JsonValueKind.Null, (await admin.GetFromJsonAsync<JsonElement>(Assignment)).GetProperty("plan").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, await SendAsync(admin, HttpMethod.Put, $"{Assignment}/{id}"));
    }

    [Fact]
    public async Task CatalogAndAssignments_RequireSelectedAdministratorAndSameGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var foreignPlan = new GymPlan { GymId = 2, Name = "Other gym" };
        var ownPlan = new GymPlan { GymId = 1, Name = "Own gym" };
        db.AddRange(foreignPlan, ownPlan);
        await db.SaveChangesAsync();

        using var denied = await trainer.GetAsync(Catalog);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(ownPlan.Id, Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>(Catalog + "?gymId=2") ?? []).GetProperty("id").GetInt64());
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(admin, HttpMethod.Put, $"{Assignment}/{foreignPlan.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(admin, HttpMethod.Put, $"/api/students/2/plan/{ownPlan.Id}"));
        using var noCsrf = await admin.PutAsync($"{Assignment}/{ownPlan.Id}", null);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
