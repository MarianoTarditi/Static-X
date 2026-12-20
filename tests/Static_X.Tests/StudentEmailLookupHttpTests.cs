using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentFlowHttpTests
{
    [Fact]
    public async Task StudentEmailLookup_MatchesExactNormalizedEmailInTheSelectedGymOnly()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var student = await app.LoginAsync(AccountRole.Student);
        using var scope = Scope(app, out var db);
        db.Alumnos.AddRange(
            new Student { Id = 3, GymId = 1, FirstName = "Carla", LastName = "Sola", Email = "CARLA@EXAMPLE.INVALID" },
            new Student { Id = 4, GymId = 2, FirstName = "Foreign", LastName = "Only", Email = "ONLY-OTHER@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        static string Path(string email) => "/api/students/lookup?email=" + Uri.EscapeDataString(email);

        using var found = await admin.GetAsync(Path("  Carla@Example.Invalid "));
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        Assert.True(found.Headers.CacheControl?.NoStore);
        var body = await found.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "id", "firstName", "lastName", "isActive", "appAccessState" }, body.EnumerateObject().Select(p => p.Name));
        Assert.Equal((3, "Carla", true, "NoAccount"), (body.GetProperty("id").GetInt32(), body.GetProperty("firstName").GetString(),
            body.GetProperty("isActive").GetBoolean(), body.GetProperty("appAccessState").GetString()));
        Assert.Equal(1, (await admin.GetFromJsonAsync<JsonElement>(Path("student@example.invalid"))).GetProperty("id").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Path("arla@example.invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Path("only-other@example.invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync(Path("not-an-email"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/students/lookup")).StatusCode);
        // Any gym trainer finds unassigned same-gym fichas, never other gyms.
        Assert.Equal(3, (await trainer.GetFromJsonAsync<JsonElement>(Path("carla@example.invalid"))).GetProperty("id").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await trainer.GetAsync(Path("only-other@example.invalid"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(Path("carla@example.invalid"))).StatusCode);
    }
}
