using System.Security.Claims;
using BLL.DTOs.Activations;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

// Lets an authenticated person who already administers a gym create another gym of its own (pending platform enablement).
[ApiController]
[Authorize]
[Route("api/account/gyms")]
public sealed class OwnGymsController : ControllerBase
{
    private readonly IActivationService activation;
    private readonly ILogger<OwnGymsController> logger;

    public OwnGymsController(IActivationService activation, ILogger<OwnGymsController> logger)
    {
        this.activation = activation;
        this.logger = logger;
    }

    [HttpPost]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EnableRateLimiting("own-gym-creation")]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Create another gym owned by the authenticated gym administrator.")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateOwnGymRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } id ||
            User.FindFirstValue("AspNet.Identity.SecurityStamp") is not { } stamp) return Forbid();
        try
        {
            var gymId = await activation.CreateOwnGymAsync(id, stamp, request, cancellationToken);
            return gymId is int created ? Ok(created) : Forbid();
        }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "Ingresá un nombre de gimnasio válido." }); }
        catch (UnauthorizedAccessException)
        { return StatusCode(403, new ProblemDetails { Status = 403, Title = "Solo quien administra un gimnasio puede crear otro." }); }
        catch (BLL.Exceptions.PlatformTenantAccessException)
        { return StatusCode(403, new ProblemDetails { Status = 403, Title = "Las cuentas de plataforma no pueden administrar un gimnasio." }); }
        catch (BLL.Exceptions.PendingGymLimitException)
        { return Conflict(new ProblemDetails { Status = 409, Title = "Ya tenés gimnasios pendientes de habilitación. Esperá a que Static-X los habilite." }); }
        catch (BLL.Exceptions.ProvisioningConflictException)
        { return Conflict(new ProblemDetails { Status = 409, Title = "La solicitud de creación del gimnasio entra en conflicto con otra." }); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            logger.LogError("Own gym creation failed. Inspect restricted database and service health without exposing request data.");
            return Problem(statusCode: 500, title: "No se pudo crear el gimnasio.");
        }
    }
}
