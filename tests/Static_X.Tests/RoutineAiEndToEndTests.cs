using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class RoutineAiEndToEndTests
{
    [Fact]
    public async Task LocalDraft_RequiresReviewedPublication_ThenStudentReadsRevisionAndClosedDraftCannotBeReused()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.Add(new StudentTrainerAssignment { GymId = 1, StudentId = 1, TrainerAccountId = "Trainer" });
            await db.SaveChangesAsync();
        }
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var payment = await app.PostAsync(trainer, "/api/payments/students/1", await app.ConfirmationAsync(trainer));
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);
        const string path = "/api/students/1/routine/ai-suggestions";
        var brief = new { goal = "strength", level = "beginner", daysPerWeek = 2, minutesPerSession = 45,
            equipment = new[] { "bodyweight" }, restrictions = new[] { "low-impact" } };
        using var generation = await app.PostAsync(trainer, path, brief);
        Assert.Equal(HttpStatusCode.Created, generation.StatusCode);
        var suggested = await generation.Content.ReadFromJsonAsync<JsonElement>();
        var id = suggested.GetProperty("id").GetGuid();
        Assert.False(suggested.GetProperty("draft").TryGetProperty("revision", out _));
        Assert.Equal(JsonValueKind.Null, (await student.GetFromJsonAsync<JsonElement>("/api/student/me/routine"))
            .GetProperty("routine").ValueKind);

        using var published = await PutAsync(trainer, "/api/students/1/routine", new
        {
            expectedRevision = (Guid?)null, aiSuggestionId = id, title = "Revisada por el profesor",
            days = new[] { new { exercises = new[] { new { name = "Caminata supervisada", sets = 3,
                durationSeconds = 45, restSeconds = 60 } } } }
        });
        Assert.Equal(HttpStatusCode.Created, published.StatusCode);
        var visible = (await student.GetFromJsonAsync<JsonElement>("/api/student/me/routine")).GetProperty("routine");
        var revision = visible.GetProperty("revision").GetGuid();
        Assert.Equal("Caminata supervisada", visible.GetProperty("days")[0].GetProperty("exercises")[0].GetProperty("name").GetString());
        Assert.False(visible.TryGetProperty("aiSuggestionId", out _));
        using (var scope = app.Factory.Services.CreateScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<StaticXDbContext>().Set<RoutineAiSuggestion>()
                .AsNoTracking().SingleAsync(s => s.Id == id);
            Assert.Equal(RoutineAiSuggestionState.Applied, stored.State);
            Assert.Equal(revision, stored.AppliedRoutineRevision);
        }

        using var reuse = await PutAsync(trainer, "/api/students/1/routine", new
        {
            expectedRevision = revision, aiSuggestionId = id,
            days = new[] { new { exercises = new[] { new { name = "No publicar", sets = 3, repetitions = 10 } } } }
        });
        Assert.Equal(HttpStatusCode.Conflict, reuse.StatusCode);
        Assert.Equal(revision, (await student.GetFromJsonAsync<JsonElement>("/api/student/me/routine"))
            .GetProperty("routine").GetProperty("revision").GetGuid());

        using var second = await app.PostAsync(trainer, path, brief);
        var discarded = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await app.PostAsync(trainer, $"{path}/{discarded}/discard", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.PostAsync(trainer, $"{path}/{discarded}/discard", null)).StatusCode);
    }

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, object body)
    {
        var token = (await client.GetFromJsonAsync<JsonElement>("/api/account/csrf")).GetProperty("token").GetString();
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }
}
