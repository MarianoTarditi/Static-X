using BLL.DTOs.Reception;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [HttpGet("settings/day-pass")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el precio del pase por día")]
    [ProducesResponseType<DayPassPriceSettings>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetDayPassPrice(CancellationToken ct) => ExecuteDayPassAsync(async (gym, role, actor, revision) =>
        Ok(await reception.GetDayPassPriceAsync(gym, role, actor, revision, ct)));

    [HttpPut("settings/day-pass")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Configurar el precio del pase por día")]
    [ProducesResponseType<DayPassPriceSettings>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetDayPassPrice([FromBody] DayPassPriceSettings request, CancellationToken ct) =>
        ExecuteDayPassAsync(async (gym, role, actor, revision) => Ok(await reception.SetDayPassPriceAsync(gym, role, actor, revision, request, ct)));

    [HttpPost("students/{studentId:int}/day-passes")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Indicar que la venta de pases por día está deshabilitada")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> SellDayPass(int studentId, [FromBody] SellDayPassRequest request, CancellationToken ct) =>
        ExecuteDayPassAsync(async (gym, role, actor, revision) =>
        {
            var receipt = await reception.SellDayPassAsync(gym, role, actor, revision, studentId, request, ct);
            return receipt is null ? NotFound() : CreatedAtAction(nameof(ReadDayPass), new { id = receipt.Id }, receipt);
        });

    [HttpGet("day-passes/{id:long}/receipt")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el comprobante de un pase por día")]
    [ProducesResponseType<DayPassReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> ReadDayPass(long id, CancellationToken ct) => ExecuteDayPassAsync(async (gym, role, actor, revision) =>
        await reception.ReadDayPassAsync(gym, role, actor, revision, id, ct) is { } receipt ? Ok(receipt) : NotFound());

    private async Task<IActionResult> ExecuteDayPassAsync(Func<int, AccountRole, string, Guid, Task<IActionResult>> action)
    {
        if (ReadReceptionStaffScope() is not { } scope) return Forbid();
        try { return await action(scope.GymId, scope.Role, scope.ActorId, scope.Revision); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Los datos del pase por día no son válidos."); }
        catch (DayPassSaleConflictException) { return Problem(statusCode: 409, title: "Los pases por día están deshabilitados. Se requiere una cuota mensual vigente."); }
    }
}
