using BLL.DTOs.Activations;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/account/activation")]
public sealed class ActivationController : ControllerBase
{
    [HttpPost("accept")]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [Authorize]
    [AllowWithoutPayment]
    [ProducesResponseType<ActivationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> AcceptMembership(AcceptMembershipRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var personId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var stamp = User.FindFirstValue("AspNet.Identity.SecurityStamp");
        if (personId is null || stamp is null) return Forbid();
        try
        {
            var result = await activation.AcceptMembershipAsync(personId, stamp, request, cancellationToken);
            return result is null ? BadRequest(new ProblemDetails { Status = 400, Title = "La aceptación de membresía no es válida." }) : Ok(result);
        }
        catch (BLL.Exceptions.PlatformTenantAccessException)
        { return StatusCode(403, new ProblemDetails { Status = 403, Title = "Las cuentas de plataforma no pueden sumarse a un gimnasio." }); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "La aceptación de membresía no está disponible temporalmente." }); }
    }

    private readonly IActivationService activation;

    public ActivationController(IActivationService activation)
    {
        this.activation = activation;
    }

    [HttpPost]
    [AllowAnonymous]
    [ProducesResponseType<ActivationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Activate(
        ActivateAccountRequest request,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        ActivationResponse? response;
        try { response = await activation.ActivateAsync(request, cancellationToken); }
        catch (BLL.Exceptions.PasswordRejectedException)
        {
            return BadRequest(new ProblemDetails { Status = 400, Type = "urn:static-x:password-rejected", Title = "La contraseña no cumple los requisitos." });
        }
        if (response is null)
            return BadRequest(new ProblemDetails
            {
                Status = 400,
                Title = "La solicitud de activación no es válida."
            });

        return Ok(response);
    }
}
