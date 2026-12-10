using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using DAL;
using Entity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentExportHttpTests
{
    private const string Path = "/api/students/export";

    [Fact]
    public async Task Export_ContainsOnlySelectedRowsAndPreservesFormulaLikeNamesAsText()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
        db.Alumnos.Add(new Student { Id = 3, GymId = 1, FirstName = "=1+1", LastName = "Test", Email = "FORMULA@EXAMPLE.INVALID", IsActive = false });
        await db.SaveChangesAsync();

        using var result = await SendAsync(admin, [3, 3]);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.True(result.Headers.CacheControl?.NoStore);
        Assert.Equal("alumnos.xlsx", result.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        await using var stream = await result.Content.ReadAsStreamAsync();
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet("Alumnos");
        Assert.Equal(2, sheet.LastRowUsed()?.RowNumber());
        Assert.Equal("Correo electrónico", sheet.Cell(1, 3).GetString());
        Assert.False(sheet.Cell(2, 1).HasFormula);
        Assert.Equal("=1+1", sheet.Cell(2, 1).GetString());
        Assert.Equal("Inactivo", sheet.Cell(2, 4).GetString());
        Assert.Equal(3, sheet.Cell(2, 5).GetValue<int>());
    }

    [Fact]
    public async Task Export_RejectsMixedTenantSelectionAndRequiresAdminAndCsrf()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        using var mixed = await SendAsync(admin, [1, 2]);
        Assert.Equal(HttpStatusCode.NotFound, mixed.StatusCode);
        using var forbidden = await SendAsync(trainer, [1]);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var missingCsrf = await admin.PostAsJsonAsync(Path, new { studentIds = new[] { 1 } });
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, int[] studentIds)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(new { studentIds }) };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
