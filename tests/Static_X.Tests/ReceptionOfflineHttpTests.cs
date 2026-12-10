using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Static_X.Tests;

public sealed class ReceptionOfflineHttpTests
{
    private const string Queue = "/api/reception/offline-records";

    [Fact]
    public async Task OfflineRecord_ReplaysAndRequiresReview_WithoutChangingAdmissionOrOccupancy()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(Entity.AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(Entity.AccountRole.Trainer);
        using var registration = await app.PostAsync(admin, "/api/reception/devices", new { name = "Front desk" });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var device = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var path = $"/api/reception/devices/{device}/offline-records/{Guid.NewGuid()}";
        var capturedAt = app.Clock.Now.AddHours(-1);
        var payload = new { studentId = 1, kind = "Entry", capturedAt };
        using var noCsrf = await trainer.PutAsJsonAsync(path, payload);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var foreignStudent = await PutAsync(trainer, path, new { studentId = 2, kind = "Entry", capturedAt });
        Assert.Equal(HttpStatusCode.NotFound, foreignStudent.StatusCode);
        using var received = await PutAsync(trainer, path, payload);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        var record = await received.Content.ReadFromJsonAsync<JsonElement>();
        var id = record.GetProperty("id").GetInt64();
        Assert.Equal(capturedAt, record.GetProperty("capturedAt").GetDateTimeOffset());
        Assert.Equal(app.Clock.Now, record.GetProperty("receivedAt").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, record.GetProperty("disposition").ValueKind);
        using var duplicate = await PutAsync(trainer, path, payload);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Equal(id, (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64());
        using var conflict = await PutAsync(trainer, path, new { studentId = 1, kind = "Exit", capturedAt });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(id, Assert.Single(await trainer.GetFromJsonAsync<JsonElement[]>(Queue) ?? []).GetProperty("id").GetInt64());

        using var reviewed = await PutAsync(admin, $"{Queue}/{id}/review", new { disposition = "Acknowledged" });
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        using var conflictingReview = await PutAsync(trainer, $"{Queue}/{id}/review", new { disposition = "Discarded" });
        Assert.Equal(HttpStatusCode.Conflict, conflictingReview.StatusCode);
        Assert.Empty(await trainer.GetFromJsonAsync<JsonElement[]>(Queue) ?? []);
        using var syncedAfterReview = await PutAsync(trainer, path, payload);
        Assert.Equal("Acknowledged", (await syncedAfterReview.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("disposition").GetString());
        var summary = await admin.GetFromJsonAsync<JsonElement>("/api/reception/summary");
        Assert.Equal(0, summary.GetProperty("totalAttempts").GetInt32());
        Assert.Equal(0, summary.GetProperty("currentOccupancy").GetInt32());
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, object payload)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
