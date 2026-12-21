using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class StudentHttpTests
{
    [Fact]
    public async Task Login_UnenrolledPerson_IsRefusedWithSpanishProblemOnlyAfterPasswordCheck()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.GymAsync();
        var client = app.Client();
        await app.SignInAsync(client, gym, AccountRole.Student);
        const string email = "staff-{0}-Student@example.invalid";
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            await db.GymMemberships.Where(m => m.GymId == gym && m.Role == AccountRole.Student)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.StudentAccessSuspended, true).SetProperty(m => m.IsEnabled, false));
        }
        var fresh = app.Client();
        var wrong = await LoginAsync(app, fresh, string.Format(email, gym), "WrongPassword1!");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var refused = await LoginAsync(app, fresh, string.Format(email, gym), "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("urn:static-x:account-unenrolled", problem.GetProperty("type").GetString());
        Assert.Equal("Tu cuenta fue dada de baja en el gimnasio. Consultá con la administración.", problem.GetProperty("title").GetString());
        Assert.False(refused.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.Contains(".AspNetCore.Identity")));
    }

    [Fact]
    public async Task Login_SuspendedInOneGymButActiveInAnother_EntersTheActiveGym()
    {
        await using var app = await TestApp.CreateAsync();
        var gym = await app.GymAsync();
        var other = await app.GymAsync();
        await app.SignInAsync(app.Client(), gym, AccountRole.Student);
        var email = $"staff-{gym}-Student@example.invalid";
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            var membership = await db.GymMemberships.SingleAsync(m => m.GymId == gym);
            membership.StudentAccessSuspended = true;
            membership.IsEnabled = false;
            db.GymMemberships.Add(new GymMembership { AccountId = membership.AccountId, GymId = other, Role = AccountRole.Trainer, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        var response = await LoginAsync(app, app.Client(), email, "CorrectPassword1!");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> LoginAsync(TestApp app, HttpClient client, string email, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/account/login") { Content = JsonContent.Create(new { email, password }) };
        request.Headers.Add("X-CSRF-TOKEN", await app.TokenAsync(client));
        return await client.SendAsync(request);
    }
}
