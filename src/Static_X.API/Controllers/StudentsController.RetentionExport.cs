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
    [HttpPost("retention/report/export")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Descargar el comparativo de retención en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, ReportSpreadsheetMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExportRetentionReport([FromBody] StudentMovementReportRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        StudentRetentionReportResponse report;
        try { report = await students.ReadRetentionAsync(gymId, actorId, revision, request, cancellationToken); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique un rango válido de 1 a 366 días en formato AAAA-MM-DD, con un período anterior representable.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Retención");
        string[] headers = ["Período", "Desde", "Hasta", "Activos al inicio", "Activos al cierre del grupo inicial", "Retención"];
        for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
        WriteRetentionPeriod(sheet, 2, "Seleccionado", report.Current);
        WriteRetentionPeriod(sheet, 3, "Anterior", report.Previous);
        sheet.Range(2, 2, 3, 3).Style.NumberFormat.Format = "dd/mm/yyyy";
        sheet.Range(2, 6, 3, 6).Style.NumberFormat.Format = "0.00%";
        sheet.Cell(5, 1).Value = "Variación (p. p.)";
        if (report.ChangePercentagePoints is { } points)
        {
            sheet.Cell(5, 2).Value = points;
            sheet.Cell(5, 2).Style.NumberFormat.Format = "0.00";
        }
        sheet.Cell(7, 1).Value = "Las celdas vacías indican datos no disponibles o un porcentaje que no se puede calcular.";
        sheet.Range(7, 1, 7, 6).Merge();
        sheet.Range(1, 1, 1, 6).Style.Font.Bold = true;
        sheet.Columns(1, 6).Width = 20;
        sheet.Column(5).Width = 36;
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), ReportSpreadsheetMediaType, "resumen-retencion.xlsx");
    }

    private static void WriteRetentionPeriod(IXLWorksheet sheet, int row, string label, StudentRetentionPeriodResponse period)
    {
        sheet.Cell(row, 1).Value = label;
        sheet.Cell(row, 2).Value = period.From.ToDateTime(TimeOnly.MinValue);
        sheet.Cell(row, 3).Value = period.To.ToDateTime(TimeOnly.MinValue);
        if (period.OpeningActive is { } opening) sheet.Cell(row, 4).Value = opening;
        if (period.RetainedActive is { } retained) sheet.Cell(row, 5).Value = retained;
        if (period.RetentionPercent is { } percent) sheet.Cell(row, 6).Value = percent / 100m;
    }
}
