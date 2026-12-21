using Static_X.API.Auth;
using BLL.DTOs.Students;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentsController
{
    [RequirePermission(Modules.Students, Actions.View)]
    [HttpGet("lookup")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Find a same-gym ficha by exact email to avoid duplicate fichas.")]
    [ProducesResponseType<StudentEmailLookupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentEmailLookupResponse>> LookupByEmail([FromQuery] string? email, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        AccountRole? role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin
            : User.IsInRole(nameof(AccountRole.Trainer)) ? AccountRole.Trainer : null;
        if (role is null || !TryGetCoachingScope(out var trainer, out var revision)) return Forbid();
        try
        {
            var match = await students.FindByEmailAsync(gymId, role, email, cancellationToken, trainer, revision);
            return match is null ? NotFound(new ProblemDetails { Status = 404, Title = "No hay una ficha con ese mail." }) : Ok(match);
        }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Ingresá un mail válido."); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }
}
