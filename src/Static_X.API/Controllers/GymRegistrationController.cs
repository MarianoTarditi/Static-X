using BLL.DTOs.Activations;
using BLL.DTOs.Gyms;
using BLL.Services.Interfaces;
using Static_X.API.Filters;
using Static_X.API.Auth;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Static_X.API.Controllers;
// Manage gym provisioning and administrator invitations exclusively for persisted platform administrators.

[ApiController]
[Authorize(Roles = "SuperAdmin")]
[Route("api/gyms")]
public sealed class GymRegistrationController : ControllerBase
{
    private readonly IActivationService activation;
    private readonly ILogger<GymRegistrationController> logger;
    private readonly IGymService gyms;

    public GymRegistrationController(IActivationService activation, ILogger<GymRegistrationController> logger, IGymService gyms)
    {
        this.activation = activation;
        this.logger = logger;
        this.gyms = gyms;
    }

    [HttpGet("{gymId:int:min(1)}/administrators")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("List safe gym administrator identity and membership access state.")]
    [ProducesResponseType<GymAdministratorListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ListAdministrators(int gymId, [FromQuery] GymListRequest request, CancellationToken cancellationToken)
    {
        return await SubscriptionActionAsync(async () =>
        {
            var result = await gyms.ListAdministratorsAsync(gymId, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                User.IsInRole("SuperAdmin"), request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }, cancellationToken);
    }

    [HttpGet("{gymId:int:min(1)}/subscription")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Read subscription status, accrued debt and a bounded ledger page in ARS cents.")]
    [ProducesResponseType<GymSubscriptionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetSubscription(int gymId, [FromQuery] GymListRequest request, CancellationToken cancellationToken)
    {
        return await SubscriptionActionAsync(async () =>
        {
            var result = await gyms.GetSubscriptionAsync(gymId, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                User.IsInRole("SuperAdmin"), request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }, cancellationToken);
    }

    [HttpPost("{gymId:int:min(1)}/subscription/operations")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Manually configure price, initially enable, suspend, resume or record a subscription payment.")]
    [ProducesResponseType<GymSubscriptionEntryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ExecuteSubscription(int gymId, GymSubscriptionRequest request, CancellationToken cancellationToken)
    {
        return await SubscriptionActionAsync(async () =>
        {
            var result = await gyms.ExecuteSubscriptionAsync(gymId, User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty,
                User.IsInRole("SuperAdmin"), request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }, cancellationToken);
    }

    private async Task<IActionResult> SubscriptionActionAsync(Func<Task<IActionResult>> action, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return await action(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud de suscripción no es válida."); }
        catch (InvalidOperationException) { return Problem(statusCode: 409, title: "La operación de suscripción entra en conflicto con el estado actual."); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Gym subscription operation failed.");
            return Problem(statusCode: 500, title: "No se pudo realizar la operación de suscripción.");
        }
    }

    [HttpGet("{gymId:int:min(1)}/administrators/invitations")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [EndpointSummary("List latest pending, expired and cancelled gym administrator invitations.")]
    [ProducesResponseType<InvitationListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ListAdministratorInvitations(int gymId, [FromQuery] InvitationListRequest request, CancellationToken cancellationToken)
    {
        return await InvitationActionAsync(async () => Ok(await activation.ListInvitationsAsync(gymId, Entity.AccountRole.SuperAdmin,
            Entity.AccountRole.GymAdmin, request, cancellationToken)), cancellationToken);
    }

    [HttpPost("{gymId:int:min(1)}/administrators/{accountId}/invitation/cancel")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Cancel pending gym administrator links without changing the account.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> CancelAdministratorInvitation(int gymId, string accountId, CancellationToken cancellationToken)
    {
        return await InvitationActionAsync(async () => await activation.CancelInvitationAsync(gymId, Entity.AccountRole.SuperAdmin,
            Entity.AccountRole.GymAdmin, accountId, cancellationToken) ? NoContent() :
                NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al administrador pendiente." }), cancellationToken);
    }

    private async Task<IActionResult> InvitationActionAsync(Func<Task<IActionResult>> action, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return await action(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud de invitación no es válida."); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Administrator invitation operation failed.");
            return Problem(statusCode: 500, title: "No se pudo realizar la operación de invitación.");
        }
    }

    [HttpGet]
    // Platform operations are independent of coverage in a selected Student membership.
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("List all gyms for global administration.")]
    [ProducesResponseType<GymListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<GymListResponse>> ListGyms([FromQuery] GymDirectoryRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await gyms.ListAsync(request, cancellationToken)); }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de página no es válida." }); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Administrative gym query failed.");
            return Problem(statusCode: 500, title: "No se pudo realizar la consulta administrativa.");
        }
    }

    [HttpGet("{gymId}/administrators/pending")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("List pending gym administrators eligible for invitation reissue.")]
    [ProducesResponseType<PendingAdministratorListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<PendingAdministratorListResponse>> ListPendingAdministrators(
        [Range(1, int.MaxValue)] int gymId, [FromQuery] GymListRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await gyms.ListPendingAdministratorsAsync(gymId, request, cancellationToken);
            return result is null ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el gimnasio." }) : Ok(result);
        }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "La consulta administrativa no es válida." }); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Pending administrator query failed.");
            return Problem(statusCode: 500, title: "No se pudo realizar la consulta administrativa.");
        }
    }

    [HttpPost("provision")]
    [AllowWithoutPayment]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<int>> RegisterGym(ProvisionGymRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try { return Ok(await activation.ProvisionAsync(request, cancellationToken)); }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de creación del gimnasio no es válida." }); }
        catch (BLL.Exceptions.ProvisioningConflictException)
        { return Conflict(new ProblemDetails { Status = 409, Title = "La clave de creación del gimnasio pertenece a otra solicitud." }); }
        catch (BLL.Exceptions.PlatformTenantAccessException)
        { return Conflict(new ProblemDetails { Status = 409, Title = "Ese correo pertenece a una cuenta de plataforma, que no puede administrar un gimnasio." }); }
        catch (InvalidOperationException)
        { return StatusCode(503, new ProblemDetails { Status = 503, Title = "La creación de gimnasios no está disponible." }); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Gym provisioning failed. Inspect restricted database and service health without exposing request data.");
            return Problem(statusCode: 500, title: "No se pudo crear el gimnasio.");
        }
    }

    [HttpPost("{gymId:int:min(1)}/administrators/{accountId}/invitation")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Resend a pending administrator invitation after one hour from last queueing.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ReissueAdministratorInvitation(int gymId, string accountId, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        try
        {
            return await activation.ReissueAsync(gymId, accountId, cancellationToken)
                ? NoContent()
                : NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al administrador pendiente." });
        }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de invitación no es válida." }); }
        catch (BLL.Exceptions.InvitationCooldownException)
        { return Conflict(new ProblemDetails { Status = 409, Title = "Puede reenviar la invitación una hora después de la última solicitud de envío." }); }
        catch (InvalidOperationException)
        { return StatusCode(503, new ProblemDetails { Status = 503, Title = "El envío de invitaciones no está disponible." }); }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Administrator invitation reissue failed. Inspect restricted database and service health without exposing request data.");
            return Problem(statusCode: 500, title: "No se pudo reemitir la invitación.");
        }
    }
}
