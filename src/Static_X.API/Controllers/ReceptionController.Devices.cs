using System.Security.Claims;
using BLL.DTOs.Reception;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class ReceptionController
{
    [HttpPost("devices")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Registrar una tablet de recepción")]
    [ProducesResponseType<ReceptionDeviceRegistrationResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ReceptionDeviceRegistrationResponse>> RegisterDevice([FromBody] RegisterReceptionDeviceRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetDeviceAdmin(out var gymId, out var actorId, out var revision)) return Forbid();
        try
        {
            var result = await reception.RegisterDeviceAsync(gymId, actorId, revision, request, cancellationToken);
            return CreatedAtAction(nameof(ReadDevice), new { deviceId = result.Id }, result);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique un nombre válido para la tablet.");
        }
    }

    [HttpGet("devices")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar las tablets de recepción")]
    [ProducesResponseType<IReadOnlyList<ReceptionDeviceResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReceptionDeviceResponse>>> ListDevices(CancellationToken cancellationToken,
        [FromQuery] int page = 1)
    {
        if (!TryGetDeviceAdmin(out var gymId, out var actorId, out var revision)) return Forbid();
        try { return Ok(await reception.ListDevicesAsync(gymId, actorId, revision, page, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == nameof(page))
        {
            return Problem(statusCode: 400, title: "La página de tablets no es válida.");
        }
    }

    [HttpGet("devices/{deviceId:guid}")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el estado de una tablet de recepción")]
    [ProducesResponseType<ReceptionDeviceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReceptionDeviceResponse>> ReadDevice(Guid deviceId, CancellationToken cancellationToken)
    {
        if (!TryGetDeviceAdmin(out var gymId, out var actorId, out var revision)) return Forbid();
        try
        {
            var device = await reception.ReadDeviceAsync(gymId, actorId, revision, deviceId, cancellationToken);
            return device is null ? NotFound() : Ok(device);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpDelete("devices/{deviceId:guid}")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Revocar una tablet de recepción")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeDevice(Guid deviceId, CancellationToken cancellationToken)
    {
        if (!TryGetDeviceAdmin(out var gymId, out var actorId, out var revision)) return Forbid();
        try
        {
            return await reception.RevokeDeviceAsync(gymId, actorId, revision, deviceId, cancellationToken) ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPost("devices/{deviceId:guid}/heartbeat")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken] // Only the explicit device credential can authorize this action.
    [AdministrativeQueryResponse]
    [EndpointSummary("Registrar el último contacto de una tablet de recepción")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeviceHeartbeat(Guid deviceId, CancellationToken cancellationToken)
    {
        const string prefix = "Bearer ";
        var authorization = Request.Headers.Authorization;
        if (authorization.Count == 1 && authorization[0] is { Length: 71 } header &&
            header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            await reception.RecordDeviceContactAsync(deviceId, header[prefix.Length..], cancellationToken))
            return NoContent();

        Response.Headers.WWWAuthenticate = "Bearer";
        return Unauthorized();
    }

    private bool TryGetDeviceAdmin(out int gymId, out string actorId, out Guid revision)
    {
        AccountScope.TryGetGymId(User, out var selectedGymId);
        gymId = selectedGymId.GetValueOrDefault();
        actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;
        return Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out revision) &&
            gymId > 0 && actorId.Length > 0;
    }
}
