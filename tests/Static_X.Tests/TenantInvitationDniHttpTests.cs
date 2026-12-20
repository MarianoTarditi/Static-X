using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DAL;
using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed partial class AccountHttpTests
{
    [Fact]
    public async Task NewStudentInvite_RequiresUniqueDniAndStoresOnlyItsLookup()
    {
        await using var app = await TestApp.CreateAsync(activation: true);
        var gym = await app.CreateGymAsync();
        using var actor = await InvitationActorAsync(app, gym);

        using var missing = await app.PostAsync(actor, InvitationsRoute, new
        { key = "no-dni", email = "nodni@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez", dni = "" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("Ingresá el DNI.", (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        using var created = await app.PostAsync(actor, InvitationsRoute, new
        { key = "with-dni", email = "condni@example.invalid", role = 3, firstName = "Ana", lastName = "Pérez", dni = "33.444.555" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        Assert.DoesNotContain("33444555", await created.Content.ReadAsStringAsync());

        using var duplicate = await app.PostAsync(actor, InvitationsRoute, new
        { key = "dup-dni", email = "otro@example.invalid", role = 3, firstName = "Beto", lastName = "Gómez", dni = "33444555" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("Ya hay una ficha con ese DNI en el gimnasio.", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());

        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        var student = await db.Alumnos.SingleAsync();
        Assert.Equal(TestDni.Lookup.Compute(gym, "33444555"), student.DniLookup);
        Assert.Single(await db.TenantInvitationRequests.ToListAsync());
    }
}
