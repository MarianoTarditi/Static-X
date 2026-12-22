using Static_X.API.Auth;
using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Activations;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/accounts/invitations")]
[Authorize(Roles = "GymAdmin,Trainer")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountInvitationsController : ControllerBase
{
    private readonly IActivationService activations;

    public AccountInvitationsController(IActivationService activations)
    {
        this.activations = activations;
    }

    /// <summary>Lists the latest persisted invitation state for an explicitly selected permitted role.</summary>
    [RequirePermission(Modules.Invitations, Actions.View)]
    [HttpGet]
    [EndpointSummary("List pending, expired and cancelled tenant invitations.")]
    [ProducesResponseType<InvitationListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<InvitationListResponse>> List([FromQuery] AccountRole role,
        [FromQuery] InvitationListRequest request, CancellationToken cancellationToken)
    {
        if (!TryGym(out var gymId) || !AccountRole.TryParse(User.FindFirstValue(ClaimTypes.Role), null, out var actor)) return Forbid();
        return Ok(await activations.ListInvitationsAsync(gymId, actor, role, request, cancellationToken));
    }

    /// <summary>Queues a replacement link after the persisted one-hour interval.</summary>
    [RequirePermission(Modules.Invitations, Actions.Create)]
    [HttpPost("{accountId}/resend")]
    [EndpointSummary("Resend a tenant invitation after one hour.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Resend(string accountId, [FromQuery] AccountRole role, CancellationToken cancellationToken)
    {
        if (!TryGym(out var gymId) || !AccountRole.TryParse(User.FindFirstValue(ClaimTypes.Role), null, out var actor)) return Forbid();
        return await activations.ResendInvitationAsync(gymId, actor, role, accountId, cancellationToken)
            ? NoContent() : NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el destinatario de la invitación." });
    }

    /// <summary>Revokes pending links without removing the account or linked student.</summary>
    [RequirePermission(Modules.Invitations, Actions.Delete)]
    [HttpPost("{accountId}/cancel")]
    [EndpointSummary("Cancel a tenant invitation immediately and idempotently.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Cancel(string accountId, [FromQuery] AccountRole role, CancellationToken cancellationToken)
    {
        if (!TryGym(out var gymId) || !AccountRole.TryParse(User.FindFirstValue(ClaimTypes.Role), null, out var actor)) return Forbid();
        return await activations.CancelInvitationAsync(gymId, actor, role, accountId, cancellationToken)
            ? NoContent() : NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el destinatario de la invitación." });
    }

    private bool TryGym(out int gymId)
    {
        return int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out gymId) && gymId > 0;
    }

    [HttpPost("students/bulk")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [RequestSizeLimit(32768)]
    [EndpointSummary("Solicitar invitaciones para las fichas seleccionadas")]
    [ProducesResponseType<IReadOnlyList<BulkStudentInvitationResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<BulkStudentInvitationResult>>> InviteStudents([FromBody] BulkStudentInvitationRequest request, CancellationToken ct)
    {
        if (!TryGym(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await activations.InviteStudentsAsync(gymId, actor, revision, request, ct)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Seleccione entre 1 y 200 fichas válidas para invitar."); }
        catch (BLL.Exceptions.ProvisioningConflictException) { return Problem(statusCode: 409, title: "La vista previa no coincide con este lote. Vuelva a revisar las invitaciones."); }
        catch (InvalidOperationException) { return Problem(statusCode: 503, title: "El servicio de invitaciones no está disponible."); }
    }

    [HttpPost("students/bulk/preview")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [Static_X.API.Filters.AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Revisar las invitaciones antes de solicitar su envío")]
    [ProducesResponseType<StudentInvitationPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StudentInvitationPreviewResponse>> PreviewStudents([FromBody] BulkStudentInvitationRequest request, CancellationToken ct)
    {
        if (!TryGym(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await activations.PreviewStudentInvitationsAsync(gymId, actor, revision, request, ct)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Seleccione entre 1 y 200 fichas válidas para revisar."); }
    }

    /// <summary>Queues a tenant invitation for an explicitly selected pending account target.</summary>
    [RequirePermission(Modules.Invitations, Actions.Create)]
    [HttpPost]
    [ProducesResponseType<AccountInvitationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AccountInvitationResponse>> Invite(InviteAccountRequest request, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var gymId) || gymId <= 0 ||
            !AccountRole.TryParse(User.FindFirstValue(ClaimTypes.Role), null, out var actorRole)) return Forbid();
        try
        {
            // Trainers carry their trusted membership revision; any same-gym ficha is eligible.
            string? trainerId = null;
            Guid? revision = null;
            if (actorRole == AccountRole.Trainer)
            {
                if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 and <= 450 } actor ||
                    !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var selected) || selected == Guid.Empty) return Forbid();
                trainerId = actor;
                revision = selected;
            }
            var result = await activations.InviteAsync(gymId, actorRole, request, cancellationToken, trainerId, revision);
            return result is null
                ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el destinatario de la invitación." })
                : Ok(result);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (BLL.Exceptions.StudentDniRejectedException exception)
        { return Problem(statusCode: 400, title: exception.Missing ? "Ingresá el DNI." : "Ingresá un DNI válido de 7 u 8 dígitos."); }
        catch (BLL.Exceptions.StudentDniConflictException)
        { return Problem(statusCode: 409, type: "urn:static-x:student-dni-conflict", title: "Ya hay una ficha con ese DNI en el gimnasio."); }
        catch (BLL.Exceptions.StudentDniUnavailableException) { return Problem(statusCode: 503, title: "La carga de DNI no está disponible en este momento."); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud de invitación no es válida. Revisá el mail, el nombre y el apellido."); }
        catch (BLL.Exceptions.StudentEmailConflictException)
        {
            return Problem(statusCode: 409, type: "urn:static-x:student-email-conflict",
                title: "Ya existe una ficha con ese mail. Usá esa ficha para invitar al alumno.");
        }
        catch (BLL.Exceptions.ProvisioningConflictException) { return Problem(statusCode: 409, title: "La invitación entra en conflicto con el estado actual."); }
        catch (BLL.Exceptions.PlatformTenantAccessException)
        { return Problem(statusCode: 409, title: "Ese correo pertenece a una cuenta de plataforma, que no puede sumarse a un gimnasio."); }
        catch (BLL.Exceptions.InvitationCooldownException) { return Problem(statusCode: 409, title: "Puede reenviar la invitación una hora después de la última solicitud de envío."); }
        catch (InvalidOperationException) { return Problem(statusCode: 503, title: "El servicio de invitaciones no está disponible."); }
    }
}
