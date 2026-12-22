using System.Globalization;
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
[Route("api/gym-users")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
public sealed class GymUsersController : ControllerBase
{
    private readonly IAccessControlService accessControl;
    private readonly ILogger<GymUsersController> logger;

    public GymUsersController(IAccessControlService accessControl, ILogger<GymUsersController> logger)
    {
        this.accessControl = accessControl;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the active administrators and trainers of the selected gym with their groups and direct permissions.")]
    [ProducesResponseType<IReadOnlyList<GymStaffResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> List(CancellationToken cancellationToken) =>
        RunAsync(async (gym, actor) => Ok(await accessControl.ListStaffAsync(gym, AccountRole.GymAdmin, actor, cancellationToken)),
            "No se pudo consultar a los usuarios.");

    [HttpPut("{accountId}/permissions")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Replace the groups and direct permissions of an active same-gym trainer.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> SetPermissions(string accountId, StaffPermissionsRequest request, CancellationToken cancellationToken) =>
        RunAsync(async (gym, _) =>
        {
            await accessControl.SetStaffPermissionsAsync(gym, AccountRole.GymAdmin, accountId, request, cancellationToken);
            return NoContent();
        }, "No se pudieron guardar los permisos.");

    [HttpPatch("{accountId}/block")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Block a same-gym administrator or trainer, never the actor or the last active administrator.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Block(string accountId, CancellationToken cancellationToken) => SetBlockedAsync(accountId, true, cancellationToken);

    [HttpPatch("{accountId}/unblock")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Restore a blocked same-gym administrator or trainer.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Unblock(string accountId, CancellationToken cancellationToken) => SetBlockedAsync(accountId, false, cancellationToken);

    private Task<IActionResult> SetBlockedAsync(string accountId, bool blocked, CancellationToken cancellationToken) =>
        RunAsync(async (gym, actor) =>
        {
            await accessControl.SetStaffBlockedAsync(gym, AccountRole.GymAdmin, actor, accountId, blocked, cancellationToken);
            return NoContent();
        }, "No se pudo cambiar el estado del usuario.");

    private async Task<IActionResult> RunAsync(Func<int, string, Task<IActionResult>> action, string failure)
    {
        if (!TryGetActor(out var gym, out var actor)) return Forbid();
        try { return await action(gym, actor); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (KeyNotFoundException) { return NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al usuario." }); }
        catch (AccessChangeRejectedException rejected) { return Problem(statusCode: 409, title: ConflictTitle(rejected.Reason)); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud no es válida."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Gym user administration failed.");
            return Problem(statusCode: 500, title: failure);
        }
    }

    private static string ConflictTitle(AccessChangeOutcome reason) =>
        reason == AccessChangeOutcome.SelfChange ? "No podés bloquear tu propia cuenta."
        : reason == AccessChangeOutcome.LastAdministrator ? "El gimnasio tiene que conservar al menos un administrador activo."
        : "La cuenta no está en un estado que permita este cambio.";

    private bool TryGetActor(out int gymId, out string accountId)
    {
        accountId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        return int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out gymId) && gymId > 0 &&
            accountId.Length > 0 && User.FindFirstValue(ClaimTypes.Role) == nameof(AccountRole.GymAdmin);
    }
}
