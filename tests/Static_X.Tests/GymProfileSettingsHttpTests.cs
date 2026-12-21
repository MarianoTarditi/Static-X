using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class GymProfileSettingsHttpTests
{
    private const string Route = "/api/gym/settings/profile";
    private const string Password = "CorrectPassword1!";
    private const string Admin = "settings-admin@example.invalid";

    [Fact]
    public async Task Profile_UsesSelectedGym_TrimsValues_AndClearsToPlatformName()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var first = await app.CreateGymAsync();
        var second = await app.CreateGymAsync();
        var administrator = await app.CreateAccountAsync(first, Admin, Password, true, AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            (await db.Gimnasios.SingleAsync(g => g.Id == second)).Name = "Other gym";
            db.GymMemberships.Add(new GymMembership { AccountId = administrator.Id, GymId = second, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }

        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        await AssertProfileAsync(await client.GetAsync(Route), null, "Test gym");
        await AssertProfileAsync(await PutAsync(client, new { displayName = "  Visible  ", address = "  Calle 12  ", phone = " +54 11 1234-5678 ", contactEmail = " contacto@example.invalid " }),
            "Visible", "Visible", "Calle 12", "+54 11 1234-5678", "contacto@example.invalid");
        await AssertProfileAsync(await client.GetAsync(Route), "Visible", "Visible", "Calle 12", "+54 11 1234-5678", "contacto@example.invalid");
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = second })).StatusCode);
        await AssertProfileAsync(await client.GetAsync(Route), null, "Other gym");
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = first })).StatusCode);
        await AssertProfileAsync(await PutAsync(client, new { displayName = "  ", address = (string?)null, phone = "\t", contactEmail = (string?)null }), null, "Test gym");
        await AssertProfileAsync(await client.GetAsync(Route), null, "Test gym");
    }

    [Fact]
    public async Task Profile_RejectsInvalidFieldsAndMissingCsrf_WithoutChangingSavedValues()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertProfileAsync(await PutAsync(client, new { displayName = "Saved" }), "Saved", "Saved");

        using var noCsrf = await client.PutAsJsonAsync(Route, new { displayName = "Rejected" });
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.True(noCsrf.Headers.CacheControl?.NoStore);
        foreach (var request in new object[]
        {
            new { displayName = new string('x', 121) },
            new { displayName = "Rejected", address = new string('x', 241) },
            new { displayName = "Rejected", phone = "not a phone" },
            new { displayName = "Rejected", phone = new string('1', 41) },
            new { displayName = "Rejected", contactEmail = "invalid-email" },
            new { displayName = "Rejected", contactEmail = new string('x', 250) + "@a.invalid" }
        })
        {
            using var response = await PutAsync(client, request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("Los datos del perfil del gimnasio no son válidos.",
                (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        }

        using var extra = await PutAsync(client, new { displayName = "Rejected", gymId = gym, isEnabled = false });
        Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);
        Assert.True(extra.Headers.CacheControl?.NoStore);
        Assert.Equal("La solicitud contiene datos no válidos.",
            (await extra.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        await AssertProfileAsync(await client.GetAsync(Route), "Saved", "Saved");
    }

    [Theory]
    [InlineData("anonymous", HttpStatusCode.Unauthorized)]
    [InlineData("platform", HttpStatusCode.Forbidden)]
    [InlineData("trainer", HttpStatusCode.Forbidden)]
    [InlineData("student", HttpStatusCode.Forbidden)]
    [InlineData("stale", HttpStatusCode.Unauthorized)]
    [InlineData("disabled", HttpStatusCode.Unauthorized)]
    public async Task Profile_DeniesReadAndWriteWithoutLiveSelectedAdministrator(string scenario, HttpStatusCode status)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var account = await app.CreateAccountAsync(gym, Admin, Password, true, scenario switch
        {
            "trainer" => AccountRole.Trainer,
            "student" => AccountRole.Student,
            _ => AccountRole.GymAdmin
        });
        using var client = app.Client();
        if (scenario == "platform")
        {
            await app.CreateGlobalAsync("platform@example.invalid", Password);
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, "platform@example.invalid", Password)).StatusCode);
        }
        else if (scenario != "anonymous")
        {
            Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        }

        if (scenario is "stale" or "disabled")
        {
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (scenario == "stale")
                (await db.GymMemberships.SingleAsync(m => m.AccountId == account.Id && m.GymId == gym)).Revision = Guid.NewGuid();
            else
                (await db.Gimnasios.SingleAsync(g => g.Id == gym)).IsEnabled = false;
            await db.SaveChangesAsync();
        }

        using var read = await client.GetAsync(Route);
        using var write = await client.PutAsJsonAsync(Route, new { displayName = "Rejected" });
        Assert.Equal(status, read.StatusCode);
        Assert.Equal(status, write.StatusCode);
        Assert.True(read.Headers.CacheControl?.NoStore);
        Assert.True(write.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Profile_RechecksMembershipInsideWriteTransaction()
    {
        var interceptor = new RevokeAtWriteStart();
        await using var app = await AccountHttpTests.TestApp.CreateAsync(tenantCommitInterceptor: interceptor);
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertProfileAsync(await PutAsync(client, new { displayName = "Saved" }), "Saved", "Saved");

        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var message = new HttpRequestMessage(HttpMethod.Put, Route) { Content = JsonContent.Create(new { displayName = "Rejected" }) };
        message.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        interceptor.Armed = true;
        using var response = await client.SendAsync(message);
        Assert.Equal(1, interceptor.Affected);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        await AssertProfileAsync(await client.GetAsync(Route), "Saved", "Saved");
    }

    [Fact]
    public async Task Profile_RefusesPlatformAdministratorWithIgnoredMembership_WithoutChangingSubscriptionData()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var platform = await app.CreateGlobalAsync(Admin, Password);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = platform, GymId = gym, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }

        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        var price = new { action = "Price", key = Guid.NewGuid(), amountCents = 10000 };
        var subscription = $"/api/gyms/{gym}/subscription";
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, subscription + "/operations", price)).StatusCode);
        var subscriptionBefore = await client.GetFromJsonAsync<JsonElement>(subscription);
        var platformListBefore = await client.GetStringAsync("/api/gyms");
        var sessionBefore = await client.GetStringAsync("/api/account/me");
        // Platform administrators never operate inside a gym, so the tenant profile stays unreachable.
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(client, new { displayName = "Visible" })).StatusCode);
        var subscriptionAfter = await client.GetFromJsonAsync<JsonElement>(subscription);
        // The enablement estimate follows the server clock; compare the stable subscription data.
        static IEnumerable<string> StableSubscriptionData(JsonElement response) => response.EnumerateObject()
            .Where(property => property.Name is not ("estimatedInitialPeriodStart" or "estimatedInitialPeriodEnd"))
            .Select(property => property.ToString());
        Assert.Equal(StableSubscriptionData(subscriptionBefore), StableSubscriptionData(subscriptionAfter));
        Assert.Equal(platformListBefore, await client.GetStringAsync("/api/gyms"));
        Assert.Equal(sessionBefore, await client.GetStringAsync("/api/account/me"));
    }

    private sealed class RevokeAtWriteStart : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
    {
        public bool Armed { get; set; }
        public int Affected { get; private set; }

        public override async ValueTask<System.Data.Common.DbTransaction> TransactionStartedAsync(
            System.Data.Common.DbConnection connection,
            Microsoft.EntityFrameworkCore.Diagnostics.TransactionEndEventData eventData,
            System.Data.Common.DbTransaction result, CancellationToken cancellationToken = default)
        {
            if (!Armed) return result;
            Armed = false;
            // Emulate a revision change after cookie validation, within the isolated SQLite write transaction.
            await using var command = connection.CreateCommand();
            command.Transaction = result;
            command.CommandText = "UPDATE GymMemberships SET Revision = @revision";
            var revision = command.CreateParameter();
            revision.ParameterName = "@revision";
            revision.Value = Guid.NewGuid();
            command.Parameters.Add(revision);
            Affected = await command.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, object request)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var message = new HttpRequestMessage(HttpMethod.Put, Route) { Content = JsonContent.Create(request) };
        message.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(message);
    }

    private static async Task AssertProfileAsync(HttpResponseMessage response, string? displayName, string effectiveDisplayName,
        string? address = null, string? phone = null, string? contactEmail = null)
    {
        using (response)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(new[] { "address", "contactEmail", "displayName", "effectiveDisplayName", "phone" },
                body.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
            Assert.Equal(displayName, body.GetProperty("displayName").GetString());
            Assert.Equal(effectiveDisplayName, body.GetProperty("effectiveDisplayName").GetString());
            Assert.Equal(address, body.GetProperty("address").GetString());
            Assert.Equal(phone, body.GetProperty("phone").GetString());
            Assert.Equal(contactEmail, body.GetProperty("contactEmail").GetString());
        }
    }
}
