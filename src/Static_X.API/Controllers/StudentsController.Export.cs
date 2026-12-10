using System.Security.Claims;
using BLL.DTOs.Students;
using ClosedXML.Excel;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentsController
{
    private const string SpreadsheetMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpPost("export")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Descargar las fichas seleccionadas en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, SpreadsheetMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportSelected([FromBody] ExportStudentsRequest request, CancellationToken ct)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        IReadOnlyList<StudentResponse>? rows;
        try { rows = await students.ExportSelectedAsync(gymId, actor, revision, request, ct); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Seleccione entre 1 y 200 fichas válidas para exportar."); }
        if (rows is null) return Problem(statusCode: 404, title: "Una o más fichas seleccionadas no están disponibles.");

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Alumnos");
        string[] headers = ["Nombre", "Apellido", "Correo electrónico", "Estado", "N.º de ficha"];
        for (var index = 0; index < headers.Length; index++) sheet.Cell(1, index + 1).Value = headers[index];
        sheet.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;
        for (var index = 0; index < rows.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var student = rows[index];
            var row = index + 2;
            sheet.Cell(row, 1).Value = student.Nombre;
            sheet.Cell(row, 2).Value = student.Apellido;
            sheet.Cell(row, 3).Value = student.Email;
            sheet.Cell(row, 4).Value = student.Activo ? "Activo" : "Inactivo";
            sheet.Cell(row, 5).Value = student.Id;
        }
        sheet.Columns(1, 2).Width = 26;
        sheet.Column(3).Width = 40;
        sheet.Columns(4, 5).Width = 16;
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), SpreadsheetMediaType, "alumnos.xlsx");
    }
}
