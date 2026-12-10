using System.Security.Claims;
using BLL.DTOs.Reception;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [HttpGet("occupants")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar quiénes tienen una visita abierta")]
    [ProducesResponseType<IReadOnlyList<ReceptionOccupantResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReceptionOccupantResponse>>> ListOccupants(CancellationToken cancellationToken,
        [FromQuery] int afterStudentId = 0)
    {
        var scope = ReadReceptionStaffScope();
        if (scope is null) return Forbid();
        if (afterStudentId < 0) return Problem(statusCode: 400, title: "El identificador de paginación no es válido.");
        var (gymId, role, actorId, revision) = scope.Value;
        try { return Ok(await reception.ListOccupantsAsync(gymId, role, actorId, revision, afterStudentId, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("visits/{visitId:long}/exit")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Registrar la salida de una visita")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RecordExit(long visitId, CancellationToken cancellationToken)
    {
        var scope = ReadReceptionStaffScope();
        if (scope is null) return Forbid();
        if (visitId <= 0) return Problem(statusCode: 400, title: "El identificador de la visita no es válido.");
        var (gymId, role, actorId, revision) = scope.Value;
        try { return await reception.RecordExitAsync(gymId, role, actorId, revision, visitId, cancellationToken) ? NoContent() : NotFound(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    private (int GymId, AccountRole Role, string ActorId, Guid Revision)? ReadReceptionStaffScope()
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return null;
        var role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin : AccountRole.Trainer;
        return (gymId.Value, role, actorId, revision);
    }
}
