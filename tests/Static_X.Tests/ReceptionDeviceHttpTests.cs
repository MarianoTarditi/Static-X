using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionDeviceHttpTests
{
    private const string Devices = "/api/reception/devices";

    [Fact]
    public async Task TabletHeartbeat_WorksWithoutStaffSession_ExpiresAndStopsAfterRevocation()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var tablet = app.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), HandleCookies = false, AllowAutoRedirect = false
        });
        using var created = await app.PostAsync(admin, Devices, new { name = "Front desk" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(created.Headers.CacheControl?.NoStore);
        var registration = await created.Content.ReadFromJsonAsync<JsonElement>();
        var path = $"{Devices}/{registration.GetProperty("id").GetGuid()}";
        Assert.EndsWith(path, created.Headers.Location?.ToString());
        var token = registration.GetProperty("token").GetString()!;
        var initial = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(JsonValueKind.Null, initial.GetProperty("lastContactAt").ValueKind);
        Assert.False(initial.GetProperty("isOnline").GetBoolean());
        Assert.False(initial.TryGetProperty("token", out _));

        using var noCredential = await admin.PostAsync(path + "/heartbeat", null);
        Assert.Equal(HttpStatusCode.Unauthorized, noCredential.StatusCode);
        var wrongToken = (token[0] == 'A' ? "B" : "A") + token[1..];
        using var wrongCredential = await SendWithCredentialAsync(tablet, path + "/heartbeat", wrongToken);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongCredential.StatusCode);
        using var qr = await SendWithCredentialAsync(tablet, "/api/reception/qr/attempts", token);
        Assert.Equal(HttpStatusCode.Unauthorized, qr.StatusCode);

        var contact = app.Clock.Now;
        using var heartbeat = await SendWithCredentialAsync(tablet, path + "/heartbeat", token);
        Assert.Equal(HttpStatusCode.NoContent, heartbeat.StatusCode);
        app.Clock.Now = contact.AddSeconds(90);
        var recent = Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>(Devices) ?? []);
        Assert.Equal(contact, recent.GetProperty("lastContactAt").GetDateTimeOffset());
        Assert.True(recent.GetProperty("isOnline").GetBoolean());
        app.Clock.Now = app.Clock.Now.AddSeconds(1);
        Assert.False((await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("isOnline").GetBoolean());
        using var csrfMissing = await admin.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.BadRequest, csrfMissing.StatusCode);
        using var revoked = await RevokeAsync(admin, path);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        using var lateHeartbeat = await SendWithCredentialAsync(tablet, path + "/heartbeat", token);
        Assert.Equal(HttpStatusCode.Unauthorized, lateHeartbeat.StatusCode);
        var final = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(contact, final.GetProperty("lastContactAt").GetDateTimeOffset());
        Assert.Equal(app.Clock.Now, final.GetProperty("revokedAt").GetDateTimeOffset());
        Assert.False(final.GetProperty("isOnline").GetBoolean());
    }

    [Fact]
    public async Task TabletManagement_RequiresSelectedGymAdmin_AndDisabledGymCannotRecordContact()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var denied = await app.PostAsync(trainer, Devices, new { name = "Desk" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var noCsrf = await admin.PostAsJsonAsync(Devices, new { name = "Desk" });
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var created = await app.PostAsync(admin, Devices, new { name = "Desk" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var registration = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = registration.GetProperty("id").GetGuid();
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.GymMemberships.Add(new GymMembership { AccountId = "GymAdmin", GymId = 2, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
        await db.SaveChangesAsync();
        using var selection = await app.PostAsync(admin, "/api/account/memberships/select", new { gymId = 2 });
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        using var foreign = await admin.GetAsync($"{Devices}/{id}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Empty(await admin.GetFromJsonAsync<JsonElement[]>(Devices) ?? []);
        using var foreignRevoke = await RevokeAsync(admin, $"{Devices}/{id}");
        Assert.Equal(HttpStatusCode.NotFound, foreignRevoke.StatusCode);

        await db.Gimnasios.Where(gym => gym.Id == 1).ExecuteUpdateAsync(change => change.SetProperty(gym => gym.IsEnabled, false));
        using var tablet = app.Factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var disabled = await SendWithCredentialAsync(tablet, $"{Devices}/{id}/heartbeat", registration.GetProperty("token").GetString()!);
        Assert.Equal(HttpStatusCode.Unauthorized, disabled.StatusCode);
        Assert.Null(await db.Set<ReceptionDevice>().Where(device => device.Id == id).Select(device => device.LastContactAt).SingleAsync());
    }

    private static async Task<HttpResponseMessage> SendWithCredentialAsync(HttpClient client, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Authorization", $"Bearer {token}");
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> RevokeAsync(HttpClient client, string path)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
