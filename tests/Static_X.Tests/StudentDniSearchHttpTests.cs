using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentFlowHttpTests
{
    [Fact]
    public async Task RosterSearch_MatchesExactDniOnlyInTheSelectedGymAlongsideTextSearch()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = Scope(app, out var db);
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Carla", LastName = "12345678", Email = "CARLA@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        using var assigned = await SendAsync(admin, HttpMethod.Put, "/api/students/1/dni", new { dni = "12345678" });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        var lookup = (await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).DniLookup;
        await db.Alumnos.Where(s => s.Id == 2).ExecuteUpdateAsync(s => s.SetProperty(x => x.DniLookup, lookup));

        async Task<int[]> SearchAsync(string search)
        {
            var page = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?page=1&pageSize=20&search=" + Uri.EscapeDataString(search));
            return page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).Order().ToArray();
        }

        Assert.Equal(new[] { 1, 3 }, await SearchAsync("12345678"));
        Assert.Equal(new[] { 1 }, await SearchAsync("12.345.678"));
        Assert.Empty(await SearchAsync("87654321"));
        Assert.Equal(new[] { 3 }, await SearchAsync("1234567"));
        Assert.Empty(await SearchAsync("student@example"));
    }
}
