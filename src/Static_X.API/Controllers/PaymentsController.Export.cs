using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Payments;
using ClosedXML.Excel;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class PaymentsController
{
    private const string SpreadsheetMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Downloads monthly paid-on collections by method for the selected gym.</summary>
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpPost("collections/report/export")]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Descargar el resumen de ingresos en Excel")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, SpreadsheetMediaType)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExportCollectionsReport([FromBody] PaymentCollectionRequest request, CancellationToken ct)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        var report = await payments.CollectionsReportAsync(gymId.Value, AccountRole.GymAdmin, actor, revision, request, ct);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Ingresos");
        string[] headers = ["Mes", "Desde", "Hasta", "Medio de pago", "Pagos válidos", "Importe cobrado (ARS)"];
        for (var index = 0; index < headers.Length; index++) sheet.Cell(1, index + 1).Value = headers[index];
        sheet.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;
        var row = 2;
        foreach (var month in report.Months)
        foreach (var method in month.Methods)
        {
            ct.ThrowIfCancellationRequested();
            sheet.Cell(row, 1).Value = month.From.ToString("MMMM yyyy", CultureInfo.GetCultureInfo("es-AR"));
            sheet.Cell(row, 2).Value = month.From.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            sheet.Cell(row, 3).Value = month.To.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            sheet.Cell(row, 4).Value = method.Method switch
            {
                var item when item == PaymentMethod.Cash => "Efectivo",
                var item when item == PaymentMethod.Transfer => "Transferencia",
                var item when item == PaymentMethod.Card => "Tarjeta (histórico)",
                _ => throw new InvalidOperationException("Unknown payment method.")
            };
            sheet.Cell(row, 5).Value = method.ValidCount;
            sheet.Cell(row, 6).Value = method.ValidCents / 100m;
            row++;
        }
        sheet.Columns(1, 5).Width = 20;
        sheet.Column(6).Width = 26;
        sheet.Column(6).Style.NumberFormat.Format = "#,##0.00";
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return File(buffer.ToArray(), SpreadsheetMediaType, "resumen-ingresos.xlsx");
    }
}
