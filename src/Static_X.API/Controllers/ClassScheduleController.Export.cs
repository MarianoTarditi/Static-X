using System.Security.Claims;
using BLL.DTOs.Classes;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ClassScheduleController
{
    private const string AttendanceSpreadsheetMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Exports present marks grouped by activity for the selected gym and date range.</summary>
    [HttpPost("attendance/report/export")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Descargar el resumen de asistencias en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, AttendanceSpreadsheetMediaType)]
    public async Task<IActionResult> ExportAttendanceReport([FromBody] ClassAttendanceReportRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        ClassAttendanceReportResponse report;
        try { report = await schedule.ReadAttendanceReportAsync(gymId.Value, actorId, revision, request, cancellationToken); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique las fechas desde y hasta en formato AAAA-MM-DD, en orden, con 1 a 366 días inclusivos.");
        }

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Asistencias");
        sheet.Cell(1, 1).Value = "Desde";
        sheet.Cell(1, 2).Value = report.From.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(1, 3).Value = "Hasta";
        sheet.Cell(1, 4).Value = report.To.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(1, 2).Style.NumberFormat.Format = "dd/mm/yyyy";
        sheet.Cell(1, 4).Style.NumberFormat.Format = "dd/mm/yyyy";
        sheet.Cell(3, 1).Value = "Actividad";
        sheet.Cell(3, 2).Value = "Asistencias";
        sheet.Range(3, 1, 3, 2).Style.Font.Bold = true;
        var row = 4;
        foreach (var activity in report.Activities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sheet.Cell(row, 1).Value = activity.Activity;
            sheet.Cell(row++, 2).Value = activity.PresentCount;
        }
        sheet.Cell(row, 1).Value = "Total";
        sheet.Cell(row, 2).Value = report.TotalPresent;
        sheet.Range(row, 1, row, 2).Style.Font.Bold = true;
        sheet.Column(1).Width = 42;
        sheet.Columns(2, 4).Width = 16;
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), AttendanceSpreadsheetMediaType, "resumen-asistencias.xlsx");
    }
}
