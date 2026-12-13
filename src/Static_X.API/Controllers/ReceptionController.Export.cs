using System.Security.Claims;
using BLL.DTOs.Reception;
using ClosedXML.Excel;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    private const string PeakHoursSpreadsheetMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpPost("report/export")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Descargar el resumen de horas pico en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, PeakHoursSpreadsheetMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExportReport([FromBody] ReceptionReportRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        ReceptionReportResponse report;
        try { report = await reception.GetReportAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique un rango válido de 1 a 366 días, con un período anterior representable.");
        }

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Horas pico");
        sheet.Cell(1, 1).Value = "Período";
        sheet.Cell(1, 2).Value = "Desde";
        sheet.Cell(1, 3).Value = "Hasta";
        sheet.Cell(1, 4).Value = "Ingresos admitidos";
        WritePeriod(sheet, 2, "Seleccionado", report.From, report.To, report.TotalAdmittedVisits);
        WritePeriod(sheet, 3, "Anterior", report.PreviousFrom, report.PreviousTo, report.PreviousTotalAdmittedVisits);
        sheet.Range(2, 2, 3, 3).Style.NumberFormat.Format = "dd/mm/yyyy";
        sheet.Cell(4, 1).Value = "Variación";
        sheet.Cell(4, 4).Value = report.AdmittedVisitsChange;
        sheet.Cell(5, 1).Value = "Horario de Buenos Aires";

        string[] headers = ["Día de la semana", "Hora de inicio", "Fechas en el período", "Ingresos admitidos", "Promedio por fecha"];
        for (var i = 0; i < headers.Length; i++) sheet.Cell(7, i + 1).Value = headers[i];
        string[] weekdays = ["Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo"];
        var row = 8;
        foreach (var cell in report.WeekdayHours)
        {
            cancellationToken.ThrowIfCancellationRequested();
            sheet.Cell(row, 1).Value = weekdays[cell.IsoWeekday - 1];
            sheet.Cell(row, 2).Value = TimeSpan.FromHours(cell.Hour);
            sheet.Cell(row, 3).Value = cell.DateCount;
            sheet.Cell(row, 4).Value = cell.AdmittedVisits;
            if (cell.AverageAdmittedVisits is { } average) sheet.Cell(row, 5).Value = average;
            row++;
        }
        sheet.Range(8, 2, row - 1, 2).Style.NumberFormat.Format = "hh:mm";
        sheet.Range(8, 5, row - 1, 5).Style.NumberFormat.Format = "0.00";
        sheet.Range(1, 1, 1, 4).Style.Font.Bold = true;
        sheet.Range(7, 1, 7, 5).Style.Font.Bold = true;
        sheet.Columns(1, 5).Width = 24;
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), PeakHoursSpreadsheetMediaType, "resumen-horas-pico.xlsx");
    }

    private static void WritePeriod(IXLWorksheet sheet, int row, string label, DateOnly from, DateOnly to, long total)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 2).Value = from.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(row, 3).Value = to.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(row, 4).Value = total;
    }
}
