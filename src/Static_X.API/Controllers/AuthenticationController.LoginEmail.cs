using System.Security.Claims;
using BLL.DTOs.Accounts;
using Entity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class AuthenticationController
{
    [HttpPost("login-email/request")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EnableRateLimiting("login-email-change")]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Solicitar la verificación de un nuevo correo de inicio de sesión")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> RequestEmailChange([FromBody] RequestLoginEmailChange request, CancellationToken ct) =>
        ExecuteEmailChangeAsync((id, stamp) => accounts.RequestLoginEmailChangeAsync(id, stamp, request, ct), false, ct);

    [HttpPost("login-email/confirm")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Confirmar el cambio de correo de inicio de sesión")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> ConfirmEmailChange([FromBody] ConfirmLoginEmailChange request, CancellationToken ct) =>
        ExecuteEmailChangeAsync((id, stamp) => accounts.ConfirmLoginEmailChangeAsync(id, stamp, request, ct), true, ct);

    private async Task<IActionResult> ExecuteEmailChangeAsync(Func<string, string, Task<LoginEmailChangeStatus>> action,
        bool confirm, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } id ||
            User.FindFirstValue("AspNet.Identity.SecurityStamp") is not { } stamp) return Forbid();
        try
        {
            var status = await action(id, stamp);
            if (status == LoginEmailChangeStatus.Success)
            {
                if (confirm) await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return NoContent();
            }

            return status switch
            {
                var item when item == LoginEmailChangeStatus.PendingInvitation => Problem(statusCode: 409, title: "Tiene una invitación vigente. Acéptela o solicite su cancelación antes de cambiar el correo."),
                var item when item == LoginEmailChangeStatus.UnavailableEmail => Problem(statusCode: 409, title: "No se puede usar el correo indicado."),
                var item when item == LoginEmailChangeStatus.DeliveryUnavailable => EmailChangeUnavailable(),
                _ => Problem(statusCode: 400, title: confirm ? "El código no es válido o ya venció." : "Revise el correo y la contraseña actual.")
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (Exception) { return EmailChangeUnavailable(); }
    }

    private ObjectResult EmailChangeUnavailable() => Problem(statusCode: 503, title: "El cambio de correo no está disponible temporalmente.");
}
