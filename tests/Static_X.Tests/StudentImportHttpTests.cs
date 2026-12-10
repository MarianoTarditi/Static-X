using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class StudentImportHttpTests
{
    [Fact]
    public async Task MixedWorkbook_PreviewsWithoutWritingAndCreatesOnlyEligibleRows()
    {
        await using var app = await PaymentHttpApp.CreateAsync();
        using var admin = await app.LoginAsync(AccountRole.GymAdmin);
        using var trainer = await app.LoginAsync(AccountRole.Trainer);
        var file = Workbook("new@example.invalid");
        using var forbidden = await SendAsync(trainer, "preview", file);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var preview = await SendAsync(admin, "preview", file);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var body = await preview.Content.ReadFromJsonAsync<JsonElement>();
        var token = body.GetProperty("previewToken").GetString()!;
        Assert.Equal(new[] { "Ready", "DuplicateInFile", "InvalidEmail", "AlreadyExists" }, Statuses(body));
        using var samePreview = await SendAsync(admin, "preview", file);
        Assert.Equal("Ready", Statuses(await samePreview.Content.ReadFromJsonAsync<JsonElement>())[0]);
        using var mismatch = await SendAsync(admin, "confirm", Workbook("different@example.invalid"), token);
        Assert.Equal(HttpStatusCode.Conflict, mismatch.StatusCode);
        using var confirmed = await SendAsync(admin, "confirm", file, token);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var imported = await confirmed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "Created", "DuplicateInFile", "InvalidEmail", "AlreadyExists" }, Statuses(imported));
        Assert.True(imported.GetProperty("rows")[0].GetProperty("studentId").GetInt32() > 0);
        using var replay = await SendAsync(admin, "confirm", file, token);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("AlreadyExists", Statuses(await replay.Content.ReadFromJsonAsync<JsonElement>())[0]);
    }

    private static string?[] Statuses(JsonElement response) => response.GetProperty("rows").EnumerateArray()
        .Select(row => row.GetProperty("status").GetString()).ToArray();

    private static byte[] Workbook(string email)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Alumnos");
        sheet.Cell(1, 1).Value = "Nombre";
        sheet.Cell(1, 2).Value = "Apellido";
        sheet.Cell(1, 3).Value = "Correo electrónico";
        var emails = new[] { email, email.ToUpperInvariant(), "invalid", "student@example.invalid" };
        for (var i = 0; i < emails.Length; i++)
        {
            sheet.Cell(i + 2, 1).Value = "Ana";
            sheet.Cell(i + 2, 2).Value = "Import";
            sheet.Cell(i + 2, 3).Value = emails[i];
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string action, byte[] file, string? token = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
        using var body = new MultipartFormDataContent();
        body.Add(new ByteArrayContent(file), "file", "alumnos.xlsx");
        if (token is not null) body.Add(new StringContent(token), "previewToken");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/students/import/{action}") { Content = body };
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString());
        return await client.SendAsync(request);
    }
}
