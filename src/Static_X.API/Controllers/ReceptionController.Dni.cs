using BLL.DTOs.Reception;
using BLL.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [HttpPost("dni/attempts")]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Registrar un intento de ingreso por DNI")]
    [ProducesResponseType<ReceptionDniResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RecordDni([FromBody] ReceptionDniRequest request, CancellationToken cancellationToken)
    {
        if (ReadReceptionStaffScope() is not { } scope) return Forbid();
        try
        {
            return Ok(await reception.RecordDniAsync(scope.GymId, scope.Role, scope.ActorId, scope.Revision, request, cancellationToken));
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (StudentDniUnavailableException) { return Problem(statusCode: 503, title: "El ingreso por DNI no está disponible en este momento."); }
    }
}
