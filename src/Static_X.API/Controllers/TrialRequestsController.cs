using System.Security.Claims;
using BLL.DTOs.Gyms;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/trial-requests")]
public sealed class TrialRequestsController : ControllerBase
{
    private readonly IGymService gyms;

    public TrialRequestsController(IGymService gyms)
    {
        this.gyms = gyms;
    }

    [HttpPost]
    [AllowAnonymous]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EnableRateLimiting("trial-request")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Enviar una solicitud de prueba")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Submit([FromBody] SubmitGymTrialRequest request, CancellationToken cancellationToken)
    {
        try { await gyms.SubmitTrialRequestAsync(request, cancellationToken); return NoContent(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Indique el nombre del gimnasio y un número de WhatsApp en formato internacional."); }
        catch (InvalidOperationException)
        { return Problem(statusCode: 409, title: "La solicitud no coincide con el envío anterior."); }
    }

    [HttpGet]
    [Authorize(Roles = "SuperAdmin")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar las solicitudes de prueba desde la plataforma")]
    [ProducesResponseType<GymTrialRequestPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List([FromQuery] GymListRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await gyms.ListTrialRequestsAsync(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty, User.IsInRole("SuperAdmin"), request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La página solicitada no es válida."); }
    }
}
