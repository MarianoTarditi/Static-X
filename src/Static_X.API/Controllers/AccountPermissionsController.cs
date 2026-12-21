using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.AccessControl;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/account/permissions")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed class AccountPermissionsController : ControllerBase
{
    private readonly IAccessControlService accessControl;

    public AccountPermissionsController(IAccessControlService accessControl)
    {
        this.accessControl = accessControl;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the effective permissions of the selected membership so the interface can hide unavailable options.")]
    [ProducesResponseType<IReadOnlyList<PermissionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (accountId is null || !int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var gym) || gym <= 0 ||
            !AccountRole.TryFromName(User.FindFirstValue(ClaimTypes.Role), out var role))
            return Forbid();
        return Ok(await accessControl.GetEffectivePermissionsAsync(gym, role, accountId, cancellationToken));
    }
}
