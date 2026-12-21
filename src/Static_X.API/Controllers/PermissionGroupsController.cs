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
[Route("api/permission-groups")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
public sealed class PermissionGroupsController : ControllerBase
{
    private readonly IAccessControlService accessControl;
    private readonly ILogger<PermissionGroupsController> logger;

    public PermissionGroupsController(IAccessControlService accessControl, ILogger<PermissionGroupsController> logger)
    {
        this.accessControl = accessControl;
        this.logger = logger;
    }

    [HttpGet("catalog")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the protected modules and the actions that apply to each one.")]
    [ProducesResponseType<IReadOnlyList<PermissionModuleResponse>>(StatusCodes.Status200OK)]
    public IActionResult Catalog() => TryGetGym(out _) ? Ok(accessControl.GetCatalog()) : Forbid();

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the permission groups of the selected gym, creating its default group the first time.")]
    [ProducesResponseType<IReadOnlyList<PermissionGroupResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(CancellationToken cancellationToken) =>
        RunAsync(async gym => Ok(await accessControl.ListGroupsAsync(gym, AccountRole.GymAdmin, cancellationToken)), "No se pudieron consultar los grupos.");

    [HttpPost]
    [AdministrativeQueryResponse]
    [EndpointSummary("Create a permission group with its module and action matrix.")]
    [ProducesResponseType<PermissionGroupResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create(PermissionGroupRequest request, CancellationToken cancellationToken) =>
        RunAsync(async gym =>
        {
            var group = await accessControl.CreateGroupAsync(gym, AccountRole.GymAdmin, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, group);
        }, "No se pudo crear el grupo.");

    [HttpPut("{id:int}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Rename a permission group and replace its matrix.")]
    [ProducesResponseType<PermissionGroupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Update(int id, PermissionGroupRequest request, CancellationToken cancellationToken) =>
        RunAsync(async gym => Ok(await accessControl.UpdateGroupAsync(gym, AccountRole.GymAdmin, id, request, cancellationToken)),
            "No se pudo guardar el grupo.");

    [HttpDelete("{id:int}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Delete a group that is not the default one and has no users.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        RunAsync(async gym =>
        {
            await accessControl.DeleteGroupAsync(gym, AccountRole.GymAdmin, id, cancellationToken);
            return NoContent();
        }, "No se pudo eliminar el grupo.", "No se puede eliminar el grupo predeterminado ni un grupo con usuarios asignados.");

    private async Task<IActionResult> RunAsync(Func<int, Task<IActionResult>> action, string failure,
        string conflict = "Ya existe un grupo con ese nombre.")
    {
        if (!TryGetGym(out var gym)) return Forbid();
        try { return await action(gym); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (KeyNotFoundException) { return NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el grupo." }); }
        catch (AccessChangeRejectedException) { return Problem(statusCode: 409, title: conflict); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Revisá el nombre y los permisos del grupo."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Permission group administration failed.");
            return Problem(statusCode: 500, title: failure);
        }
    }

    private bool TryGetGym(out int gymId) =>
        int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out gymId) && gymId > 0 &&
        User.FindFirstValue(ClaimTypes.Role) == nameof(AccountRole.GymAdmin);
}
