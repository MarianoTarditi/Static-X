using System.Globalization;
using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using BLL.DTOs.Students;
using BLL.Services.Interfaces;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/students/import")]
[Authorize(Roles = "GymAdmin")]
[Consumes("multipart/form-data")]
[RequestSizeLimit(1_100_000)]
[RequestFormLimits(MultipartBodyLengthLimit = 1_100_000, ValueLengthLimit = 4096)]
public sealed class StudentImportController : ControllerBase
{
    private readonly IStudentService students;
    private readonly IDataProtector protector;

    public StudentImportController(IStudentService students, IDataProtectionProvider protection)
    {
        this.students = students;
        protector = protection.CreateProtector("Static-X.StudentExcelImport.v1");
    }

    [HttpPost("preview")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Revisar las filas de un archivo de alumnos")]
    [ProducesResponseType<StudentImportResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<StudentImportResponse>> Preview(IFormFile file, CancellationToken ct) => ProcessAsync(file, null, false, ct);

    [HttpPost("confirm")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Importar las filas válidas del archivo revisado")]
    [ProducesResponseType<StudentImportResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<StudentImportResponse>> Confirm(IFormFile file, [FromForm] string previewToken, CancellationToken ct) =>
        ProcessAsync(file, previewToken, true, ct);

    private async Task<ActionResult<StudentImportResponse>> ProcessAsync(IFormFile file, string? token, bool confirm, CancellationToken ct)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        if (file is null || file.Length is <= 0 or > 1_048_576 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: 400, title: "Seleccione un archivo .xlsx de hasta 1 MB.");

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var binding = FormattableString.Invariant($"{gymId}|{revision:N}|{Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)))}|{actorId}");
        if (confirm)
        {
            try
            {
                if (token is null || protector.Unprotect(token) != binding) return PreviewMismatch();
            }
            catch (CryptographicException) { return PreviewMismatch(); }
        }

        IReadOnlyList<StudentImportRow> rows;
        try { rows = ReadRows(buffer, ct); }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            return Problem(statusCode: 400, title: "No se pudo leer el archivo. Use una hoja con las columnas Nombre, Apellido y Correo electrónico y hasta 200 filas de datos.");
        }

        try
        {
            var result = await students.ImportAsync(gymId.Value, actorId, revision, rows, confirm, ct);
            return Ok(new StudentImportResponse(result, confirm ? null : protector.Protect(binding)));
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    private ObjectResult PreviewMismatch() => Problem(statusCode: 409, title: "El archivo no coincide con la vista previa. Revise el archivo nuevamente.");

    private static IReadOnlyList<StudentImportRow> ReadRows(MemoryStream buffer, CancellationToken ct)
    {
        buffer.Position = 0;
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true))
        {
            if (archive.Entries.Count > 128 || archive.Entries.Sum(entry => entry.Length) > 8_388_608 ||
                archive.Entries.Any(entry => entry.FullName.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Workbook exceeds import limits.");
        }
        buffer.Position = 0;
        using var workbook = new XLWorkbook(buffer);
        var sheet = workbook.Worksheets.First();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        if (lastRow is < 2 or > 201 || lastColumn is < 3 or > 32) throw new InvalidDataException("Invalid worksheet dimensions.");

        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i <= lastColumn; i++)
        {
            var text = ReadText(sheet.Cell(1, i))?.Trim();
            var key = text?.ToUpperInvariant() switch
            {
                "NOMBRE" => "FirstName", "APELLIDO" => "LastName",
                "EMAIL" or "CORREO" or "CORREO ELECTRÓNICO" or "CORREO ELECTRONICO" => "Email", _ => null
            };
            if (key is not null && !headers.TryAdd(key, i)) throw new InvalidDataException("Repeated import header.");
        }
        if (headers.Count != 3) throw new InvalidDataException("Missing import headers.");

        var rows = new List<StudentImportRow>();
        for (var row = 2; row <= lastRow; row++)
        {
            ct.ThrowIfCancellationRequested();
            var first = ReadText(sheet.Cell(row, headers["FirstName"]));
            var last = ReadText(sheet.Cell(row, headers["LastName"]));
            var email = ReadText(sheet.Cell(row, headers["Email"]));
            if (first == string.Empty && last == string.Empty && email == string.Empty) continue;
            rows.Add(new StudentImportRow(row, first, last, email));
        }
        if (rows.Count == 0) throw new InvalidDataException("No import rows.");
        return rows;
    }

    private static string? ReadText(IXLCell cell)
    {
        if (cell.HasFormula) return null;
        var value = cell.Value;
        if (value.IsBlank) return string.Empty;
        return value.IsText && value.GetText().Length <= 320 ? value.GetText() : null;
    }
}
