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
    public async Task CreateFicha_RequiresAValidUniqueDniAndNeverReturnsIt()
    {
        await using var app = await PaymentHttpApp.CreateAsync(enableDni: true);
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = Scope(app, out var db);

        async Task<(HttpStatusCode Status, string Body)> CreateAsync(object body)
        {
            using var reply = await SendAsync(admin, HttpMethod.Post, "/api/students", body);
            return (reply.StatusCode, await reply.Content.ReadAsStringAsync());
        }

        var missing = await CreateAsync(new { nombre = "Ana", apellido = "Sin", email = "sin@example.invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.Status);
        Assert.Equal("Ingresá el DNI.", JsonDocument.Parse(missing.Body).RootElement.GetProperty("title").GetString());
        var invalid = await CreateAsync(new { nombre = "Ana", apellido = "Mal", email = "mal@example.invalid", dni = "12-345" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.Status);
        Assert.Equal("Ingresá un DNI válido de 7 u 8 dígitos.", JsonDocument.Parse(invalid.Body).RootElement.GetProperty("title").GetString());

        var created = await CreateAsync(new { nombre = "Ana", apellido = "Bien", email = "bien@example.invalid", dni = "40.111.222" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.DoesNotContain("40111222", created.Body);
        Assert.DoesNotContain("40.111.222", created.Body);
        Assert.DoesNotContain("dni", created.Body, StringComparison.OrdinalIgnoreCase);
        var id = JsonDocument.Parse(created.Body).RootElement.GetProperty("id").GetInt32();
        var stored = await db.Alumnos.AsNoTracking().SingleAsync(s => s.Id == id);
        Assert.Equal(TestDni.Lookup.Compute(1, "40111222"), stored.DniLookup);

        var duplicate = await CreateAsync(new { nombre = "Otra", apellido = "Igual", email = "igual@example.invalid", dni = "40111222" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.Status);
        Assert.Equal("Ya hay una ficha con ese DNI en el gimnasio.", JsonDocument.Parse(duplicate.Body).RootElement.GetProperty("title").GetString());
        Assert.False(await db.Alumnos.AnyAsync(s => s.Email == "IGUAL@EXAMPLE.INVALID"));

        var roster = await admin.GetFromJsonAsync<JsonElement>("/api/students/roster?page=1&pageSize=20");
        var rows = roster.GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetInt32(), row => row.GetProperty("hasDni").GetBoolean());
        Assert.True(rows[id]);
        Assert.False(rows[1]);
        Assert.DoesNotContain(stored.DniLookup!, roster.GetRawText());
    }
}
