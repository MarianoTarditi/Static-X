using BLL.DTOs.Reception;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [HttpPut("devices/{deviceId:guid}/offline-records/{eventId:guid}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Sincronizar un registro de recepción sin conexión")]
    [ProducesResponseType<ReceptionOfflineRecordResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReceptionOfflineRecordResponse>> ReceiveOffline(Guid deviceId, Guid eventId,
        [FromBody] ReceptionOfflineRecordRequest request, CancellationToken cancellationToken)
    {
        if (ReadReceptionStaffScope() is not { } scope) return Forbid();
        var (gymId, role, actorId, revision) = scope;
        try
        {
            var row = await reception.ReceiveOfflineAsync(gymId, role, actorId, revision, deviceId, eventId, request, cancellationToken);
            return row is null ? NotFound() : Ok(row);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "El registro de recepción no es válido."); }
        catch (ReceptionOfflineConflictException)
        { return Problem(statusCode: 409, title: "El identificador ya está asociado a otro registro de recepción."); }
    }

    [HttpGet("offline-records")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar registros sin conexión pendientes de revisión")]
    [ProducesResponseType<IReadOnlyList<ReceptionOfflineRecordResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReceptionOfflineRecordResponse>>> ListPendingOffline(CancellationToken cancellationToken,
        [FromQuery] long afterId = 0)
    {
        if (ReadReceptionStaffScope() is not { } scope) return Forbid();
        if (afterId < 0) return Problem(statusCode: 400, title: "El identificador de paginación no es válido.");
        var (gymId, role, actorId, revision) = scope;
        try { return Ok(await reception.ListPendingOfflineAsync(gymId, role, actorId, revision, afterId, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("offline-records/{id:long}/review")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Revisar un registro de recepción recibido sin conexión")]
    [ProducesResponseType<ReceptionOfflineRecordResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReceptionOfflineRecordResponse>> ReviewOffline(long id,
        [FromBody] ReceptionOfflineReviewRequest request, CancellationToken cancellationToken)
    {
        if (ReadReceptionStaffScope() is not { } scope) return Forbid();
        var (gymId, role, actorId, revision) = scope;
        try
        {
            var row = await reception.ReviewOfflineAsync(gymId, role, actorId, revision, id, request, cancellationToken);
            return row is null ? NotFound() : Ok(row);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "La decisión de revisión no es válida."); }
        catch (ReceptionOfflineConflictException)
        { return Problem(statusCode: 409, title: "El registro ya tiene una decisión de revisión."); }
    }
}
