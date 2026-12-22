using System.Security.Claims;
using BLL.DTOs.AccessControl;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/platform/users")]
[Authorize(Roles = nameof(AccountRole.SuperAdmin))]
public sealed class PlatformUsersController : ControllerBase
{
    private readonly IPlatformUserService users;
    private readonly ILogger<PlatformUsersController> logger;

    public PlatformUsersController(IPlatformUserService users, ILogger<PlatformUsersController> logger)
    {
        this.users = users;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("List people on the platform, filtered by email or name, with their gyms and roles.")]
    [ProducesResponseType<PlatformUserListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> List([FromQuery] PlatformUserListRequest request, CancellationToken cancellationToken) =>
        RunAsync(async actor => Ok(await users.ListAsync(actor, request, cancellationToken)), "No se pudo consultar a los usuarios.");

    [HttpPatch("{accountId}/block")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Block a person on the whole platform and close all of their sessions.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Block(string accountId, CancellationToken cancellationToken) =>
        RunAsync(async actor => { await users.SetEnabledAsync(actor, accountId, false, cancellationToken); return NoContent(); },
            "No se pudo bloquear la cuenta.");

    [HttpPatch("{accountId}/unblock")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Restore a blocked person on the platform.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Unblock(string accountId, CancellationToken cancellationToken) =>
        RunAsync(async actor => { await users.SetEnabledAsync(actor, accountId, true, cancellationToken); return NoContent(); },
            "No se pudo desbloquear la cuenta.");

    [HttpPatch("{accountId}/platform-admin/grant")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Grant platform administrator authority to an active confirmed person without gym memberships.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Grant(string accountId, CancellationToken cancellationToken) =>
        RunAsync(async actor => { await users.SetPlatformAdministratorAsync(actor, accountId, true, cancellationToken); return NoContent(); },
            "No se pudo designar al administrador.");

    [HttpPatch("{accountId}/platform-admin/revoke")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Revoke platform administrator authority, never the actor's own or the last one.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Revoke(string accountId, CancellationToken cancellationToken) =>
        RunAsync(async actor => { await users.SetPlatformAdministratorAsync(actor, accountId, false, cancellationToken); return NoContent(); },
            "No se pudo quitar el permiso de administrador.");

    private async Task<IActionResult> RunAsync(Func<string, Task<IActionResult>> action, string failure)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(actor) || User.FindFirstValue("platform_admin") != "true") return Forbid();
        try { return await action(actor); }
        catch (KeyNotFoundException) { return NotFound(new ProblemDetails { Status = 404, Title = "No se encontró la cuenta." }); }
        catch (AccessChangeRejectedException rejected) { return Problem(statusCode: 409, title: ConflictTitle(rejected.Reason)); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud no es válida."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Platform user administration failed.");
            return Problem(statusCode: 500, title: failure);
        }
    }

    private static string ConflictTitle(AccessChangeOutcome reason) =>
        reason == AccessChangeOutcome.SelfChange ? "No podés aplicar este cambio sobre tu propia cuenta."
        : reason == AccessChangeOutcome.LastAdministrator ? "La plataforma tiene que conservar al menos un administrador activo."
        : "Solo se puede designar a una cuenta activa y confirmada que no pertenezca a ningún gimnasio.";
}
