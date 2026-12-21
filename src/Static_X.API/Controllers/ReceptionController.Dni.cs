using BLL.DTOs.Reception;
using System.Security.Claims;
using BLL.Exceptions;
using Entity;
using Static_X.API.Auth;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [RequirePermission(Modules.Reception, Actions.Create)]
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

    private (int GymId, AccountRole Role, string ActorId, Guid Revision)? ReadReceptionStaffScope()
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return null;
        var role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin : AccountRole.Trainer;
        return (gymId.Value, role, actorId, revision);
    }
}
