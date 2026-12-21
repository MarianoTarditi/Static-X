using System.Security.Claims;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/account")]
public sealed partial class AuthenticationController : ControllerBase
{
    [HttpGet("memberships")]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [AllowWithoutPayment]
    [Authorize]
    [ProducesResponseType<MembershipResponse[]>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Memberships(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is null) return Forbid();
        try { return Ok(await accounts.ListMembershipsAsync(id, cancellationToken)); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "Las membresías no están disponibles temporalmente." }); }
    }

    [HttpGet("memberships/unavailable")]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [AllowWithoutPayment]
    [Authorize]
    [ProducesResponseType<UnavailableMembershipResponse[]>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> UnavailableMemberships(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is null) return Forbid();
        try { return Ok(await accounts.ListUnavailableMembershipsAsync(id, cancellationToken)); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "Las membresías no están disponibles temporalmente." }); }
    }

    [HttpPost("memberships/select")]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [AllowWithoutPayment]
    [Authorize]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> SelectMembership(SelectMembershipRequest request, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var stamp = User.FindFirstValue("AspNet.Identity.SecurityStamp");
        if (id is null || stamp is null) return Forbid();
        try
        {
            var session = await accounts.SelectMembershipAsync(id, request.GymId, stamp, cancellationToken);
            return session is null ? NotFound(new ProblemDetails { Status = 404, Title = "La membresía no está disponible." }) : Ok(session);
        }
        catch (BLL.Exceptions.PlatformTenantAccessException)
        { return StatusCode(403, new ProblemDetails { Status = 403, Title = "Las cuentas de plataforma no pueden entrar a un gimnasio." }); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "La selección de membresía no está disponible temporalmente." }); }
    }

    private readonly IAccountService accounts;
    private readonly IAntiforgery antiforgery;

    public AuthenticationController(IAccountService accounts, IAntiforgery antiforgery)
    {
        this.accounts = accounts;
        this.antiforgery = antiforgery;
    }

    // The antiforgery cookie is HttpOnly; the request token is returned only to same-origin callers.
    [HttpGet("csrf")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [AllowAnonymous]
    public IActionResult Csrf()
    {
        Response.Headers.CacheControl = "no-cache, no-store";
        return Ok(new CsrfResponse(antiforgery.GetAndStoreTokens(HttpContext).RequestToken));
    }

    [HttpPost("login")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [AllowAnonymous]
    public async Task<ActionResult<AccountResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        AccountResponse? account;
        try { account = await accounts.SignInAsync(request.GymId, request, cancellationToken); }
        catch (BLL.Exceptions.AccountUnenrolledException)
        {
            Response.Headers.CacheControl = "no-store";
            return StatusCode(403, new ProblemDetails
            {
                Status = 403,
                Type = "urn:static-x:account-unenrolled",
                Title = "Tu cuenta fue dada de baja en el gimnasio. Consultá con la administración."
            });
        }
        if (account is null)
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Las credenciales no son válidas." });
        Response.Headers.CacheControl = "no-store";
        return Ok(account);
    }

    [HttpPost("logout")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout()
    {
        if (CurrentSession() is not { } session) return Forbid();
        await accounts.RevokeSessionAsync(session.AccountId, session.Stamp, session.Id, session.Id, HttpContext.RequestAborted);
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    [HttpPost("change-password")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (id is null)
            return Forbid();
        Response.Headers.CacheControl = "no-store";
        if (!await accounts.ChangePasswordAsync(id, request, cancellationToken))
            return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de cambio de contraseña no es válida." });

        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [AllowAnonymous]
    [EnableRateLimiting("password-recovery")]
    [ProducesResponseType<ForgotPasswordResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        SecureResponse();
        try { return Accepted(await accounts.ForgotAsync(request, cancellationToken)); }
        catch (ArgumentException) { return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de recuperación no es válida." }); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "La recuperación de contraseña no está disponible." }); }
    }

    [HttpPost("reset-password")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        SecureResponse();
        string? accountId;
        try { accountId = await accounts.ResetAsync(request, cancellationToken); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (BLL.Exceptions.PasswordRejectedException)
        {
            return BadRequest(new ProblemDetails { Status = 400, Type = "urn:static-x:password-rejected", Title = "La contraseña no cumple los requisitos." });
        }
        catch (Exception) { return StatusCode(503, new ProblemDetails { Status = 503, Title = "La recuperación de contraseña no está disponible." }); }
        if (accountId is null)
            return BadRequest(new ProblemDetails { Status = 400, Title = "La solicitud de restablecimiento de contraseña no es válida." });
        // Do not sign out a different account that happens to open this recovery link.
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == accountId)
            await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return NoContent();
    }

    private void SecureResponse()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    [HttpGet("me")]
    [Static_X.API.Auth.AllowWithoutPayment]
    [Authorize]
    public async Task<ActionResult<AccountResponse>> Me(CancellationToken cancellationToken)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gymId) || id is null)
            return Forbid();
        var account = await accounts.FindByIdAsync(gymId, id, cancellationToken);
        if (account is null || User.FindFirstValue(ClaimTypes.Role) != account.Role?.ToString())
            return Forbid();
        Response.Headers.CacheControl = "no-store";
        return Ok(account);
    }
}
