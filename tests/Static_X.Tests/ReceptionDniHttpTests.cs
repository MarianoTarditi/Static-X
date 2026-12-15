using System.Net;
using System.Net.Http.Json;
using Entity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Static_X.Tests;

public sealed partial class ClassBookingWriteHttpTests
{
    [Fact]
    public async Task ReceptionDni_OnlyAdmitsCurrentCoverageAndUsesTheLatestAssignment()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        var day = new DateOnly(2026, 12, 6);
        app.Clock.Now = new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero);
        await SeedCoverageAsync(app, 1, day.AddDays(1));
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = Scope(app, out var db);
        const string editor = "/api/students/1/dni";
        const string reception = "/api/reception/dni/attempts";
        async Task<bool> Enter(string dni)
        {
            using var reply = await app.PostAsync(trainer, reception, new { dni });
            Assert.True(reply.Headers.CacheControl?.NoStore);
            return await reply.Content.ReadFromJsonAsync<bool>();
        }

        Assert.False(await admin.GetFromJsonAsync<bool>(editor));
        Assert.False(await Enter("12345678"));
        using var assigned = await SendAsync(admin, HttpMethod.Put, editor, new { dni = "12.345.678" });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        Assert.True(await admin.GetFromJsonAsync<bool>(editor));
        Assert.Matches("^[0-9A-F]{64}$", (await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == 1)).DniLookup!);
        Assert.True(await Enter("12345678"));
        var visit = await db.Set<ReceptionVisit>().AsNoTracking().SingleAsync();
        Assert.Equal(1, visit.StudentId);
        using var corrected = await SendAsync(admin, HttpMethod.Put, editor, new { dni = "23456789" });
        Assert.Equal(HttpStatusCode.NoContent, corrected.StatusCode);
        Assert.False(await Enter("12345678"));
        app.Clock.Now = app.Clock.Now.AddDays(1);
        Assert.False(await Enter("23456789"));
        Assert.Equal(1, await db.Set<ReceptionVisit>().CountAsync());
        using var cleared = await SendAsync(admin, HttpMethod.Put, editor, new { dni = (string?)null });
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.False(await admin.GetFromJsonAsync<bool>(editor));
        Assert.False(await Enter("23456789"));
    }

    [Fact]
    public async Task ReceptionDni_RejectsDuplicateAndUnauthorizedAssignmentsInTheSelectedGym()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var scope = Scope(app, out var db);
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "Other", LastName = "Local", Email = "OTHER@EXAMPLE.INVALID" });
        await db.SaveChangesAsync();
        using var assigned = await SendAsync(admin, HttpMethod.Put, "/api/students/1/dni", new { dni = "12345678" });
        Assert.Equal(HttpStatusCode.NoContent, assigned.StatusCode);
        using var duplicate = await SendAsync(admin, HttpMethod.Put, "/api/students/3/dni", new { dni = "12.345.678" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var foreign = await SendAsync(admin, HttpMethod.Put, "/api/students/2/dni", new { dni = "98765432" });
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var denied = await SendAsync(trainer, HttpMethod.Put, "/api/students/3/dni", new { dni = "98765432" });
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var missing = await SendAsync(admin, HttpMethod.Put, "/api/students/1/dni", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.True(await admin.GetFromJsonAsync<bool>("/api/students/1/dni"));
        Assert.False(await admin.GetFromJsonAsync<bool>("/api/students/3/dni"));
    }
}
