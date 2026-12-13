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
    private const string ReportSpreadsheetMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("movements/report/detail")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el detalle mensual de altas, bajas y reactivaciones")]
    [ProducesResponseType<StudentMovementDetailPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentMovementDetailPageResponse>> MovementDetails([FromQuery] StudentMovementDetailRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await students.ReadMovementDetailsAsync(gymId, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique fechas válidas del mismo mes y una página con un tamaño de 1 a 100.");
        }
    }

    [HttpPost("movements/report/export")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Descargar el resumen mensual de altas y bajas en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, ReportSpreadsheetMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExportMovementsReport([FromBody] StudentMovementReportRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        StudentMovementReportResponse report;
        try { report = await students.ReadMovementsAsync(gymId, actorId, revision, request, cancellationToken); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique las fechas desde y hasta en formato AAAA-MM-DD, en orden, con 1 a 366 días inclusivos.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Altas y bajas");
        sheet.Cell(1, 1).Value = "Desde";
        sheet.Cell(1, 2).Value = report.From.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(1, 3).Value = "Hasta";
        sheet.Cell(1, 4).Value = report.To.ToDateTime(TimeOnly.MinValue);
        sheet.Range(1, 2, 1, 4).Style.NumberFormat.Format = "dd/mm/yyyy";
        sheet.Cell(2, 1).Value = report.Months.Count == 0 ? "Sin cobertura de historial en el período"
            : "Solo se incluyen fechas con historial registrado";
        sheet.Range(2, 1, 2, 6).Merge();

        string[] headers = ["Desde", "Hasta", "Altas", "Bajas", "Reactivaciones", "Cambio neto"];
        for (var i = 0; i < headers.Length; i++) sheet.Cell(4, i + 1).Value = headers[i];
        sheet.Range(4, 1, 4, 6).Style.Font.Bold = true;
        var row = 5;
        foreach (var month in report.Months)
        {
            sheet.Cell(row, 1).Value = month.From.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = month.To.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 3).Value = month.Registrations;
            sheet.Cell(row, 4).Value = month.Deactivations;
            sheet.Cell(row, 5).Value = month.Reactivations;
            sheet.Cell(row++, 6).Value = month.NetActiveChange;
        }
        if (row > 5)
        {
            sheet.Range(5, 1, row - 1, 2).Style.NumberFormat.Format = "dd/mm/yyyy";
            sheet.Cell(row, 1).Value = "Total";
            sheet.Cell(row, 3).Value = report.Months.Sum(month => month.Registrations);
            sheet.Cell(row, 4).Value = report.Months.Sum(month => month.Deactivations);
            sheet.Cell(row, 5).Value = report.Months.Sum(month => month.Reactivations);
            sheet.Cell(row, 6).Value = report.NetActiveChange;
            sheet.Range(row, 1, row, 6).Style.Font.Bold = true;
        }
        sheet.Columns(1, 6).Width = 18;
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), ReportSpreadsheetMediaType, "resumen-altas-y-bajas.xlsx");
    }
}
