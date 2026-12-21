using System.Security.Claims;
using BLL.DTOs.Accounts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class AuthenticationController
{
    [HttpGet("sessions")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar las sesiones activas de la cuenta")]
    [ProducesResponseType<AccountSessionResponse[]>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListSessions(CancellationToken ct, [FromQuery] int page = 1)
    {
        if (CurrentSession() is not { } session) return Forbid();
        try { return Ok(await accounts.ListSessionsAsync(session.AccountId, session.Stamp, session.Id, page, ct)); }
        catch (ArgumentOutOfRangeException) { return Problem(statusCode: 400, title: "La página de sesiones no es válida."); }
    }

    [HttpDelete("sessions/{id:guid}")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Cerrar una sesión específica de la cuenta")]
    [EndpointDescription("Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(Guid id, CancellationToken ct)
    {
        if (CurrentSession() is not { } session) return Forbid();
        if (id == Guid.Empty) return Problem(statusCode: 400, title: "El identificador de sesión no es válido.");
        if (!await accounts.RevokeSessionAsync(session.AccountId, session.Stamp, session.Id, id, ct))
            return Problem(statusCode: 404, title: "La sesión no está disponible.");
        if (id == session.Id) await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return NoContent();
    }

    [HttpPost("sessions/revoke-others")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Cerrar todas las demás sesiones de la cuenta")]
    [EndpointDescription("Requiere X-CSRF-TOKEN. Mantiene abierta la sesión actual.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RevokeOtherSessions(CancellationToken ct)
    {
        if (CurrentSession() is not { } session) return Forbid();
        try
        {
            return await accounts.RevokeOtherSessionsAsync(session.AccountId, session.Stamp, session.Id, ct) is null ? Forbid() : NoContent();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    private (string AccountId, string Stamp, Guid Id)? CurrentSession() =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) is { } accountId &&
        User.FindFirstValue("AspNet.Identity.SecurityStamp") is { } stamp &&
        Guid.TryParseExact(User.FindFirstValue("account_session_id"), "N", out var id) && id != Guid.Empty
            ? (accountId, stamp, id) : null;
}
