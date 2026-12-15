using System.Security.Claims;
using BLL.DTOs.Payments;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class PaymentsController
{
    [HttpGet("reminders/activity")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la actividad simulada de recordatorios")]
    [ProducesResponseType<ReminderActivityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ReminderActivity([FromQuery] ReminderActivityRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.ReadReminderActivityAsync(gymId.Value, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "El estado o la página de actividad no son válidos."); }
    }
    [HttpGet("reminders/schedule")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el calendario de recordatorios de cuota")]
    [ProducesResponseType<FeeReminderScheduleSettings>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReminderSchedule(CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.ReadReminderScheduleAsync(gymId.Value, actorId, revision, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("reminders/schedule")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Guardar el calendario de recordatorios de cuota")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SaveReminderSchedule([FromBody] FeeReminderScheduleSettings request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try
        {
            await payments.SaveReminderScheduleAsync(gymId.Value, actorId, revision, request, cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Indique el estado y un horario válido para cada etapa."); }
    }
    [HttpPost("reminders/simulations")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Registrar una simulación de recordatorios de cuota")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RecordReminderSimulation([FromBody] RecordReminderSimulationRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try
        {
            var recorded = await payments.RecordReminderSimulationAsync(gymId.Value, actorId, revision, request, cancellationToken);
            return recorded is { } count ? Ok(count) : Problem(statusCode: 409, title: "La etapa está desactivada, la fecha de referencia cambió o la simulación supera el límite de registros.");
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "La etapa de recordatorios no es válida."); }
    }

    [HttpGet("reminders/simulations")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el historial de simulaciones de recordatorios")]
    [ProducesResponseType<ReminderSimulationHistoryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReminderSimulationHistory([FromQuery] CashClosingHistoryRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.ReadReminderSimulationHistoryAsync(gymId.Value, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "La página de simulaciones no es válida."); }
    }
    [HttpGet("reminders/preview")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la vista previa de recordatorios de cuota")]
    [ProducesResponseType<PaymentReminderPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ReminderPreview([FromQuery] PaymentReminderPreviewRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.ReadReminderPreviewAsync(gymId.Value, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "La etapa o la página de recordatorios no es válida."); }
    }
}
