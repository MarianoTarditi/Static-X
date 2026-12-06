using System.Security.Claims;
using BLL.DTOs.Reception;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/reception")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed class ReceptionController : ControllerBase
{
    private readonly IReceptionService reception;

    public ReceptionController(IReceptionService reception)
    {
        this.reception = reception;
    }

    [HttpGet("attempts")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [EndpointSummary("Historial de intentos de ingreso del día")]
    [EndpointDescription("Lista los intentos registrados en el gimnasio seleccionado durante la fecha actual de Buenos Aires.")]
    [ProducesResponseType<ReceptionHistoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionHistoryResponse>> History([FromQuery] ReceptionHistoryRequest request, CancellationToken cancellationToken)
    {
        if (!User.IsInRole(nameof(AccountRole.GymAdmin)) ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetHistoryAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: "La paginación del historial de recepción no es válida.");
        }
    }

    [HttpPost("qr/attempts")]
    [EndpointSummary("Registro de un intento de ingreso por QR")]
    [EndpointDescription("Canjea un pase del gimnasio seleccionado una sola vez y vuelve a evaluar el ingreso. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType<ReceptionReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionReceiptResponse>> Scan([FromBody] ReceptionPassRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        AccountRole? role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin
            : User.IsInRole(nameof(AccountRole.Trainer)) ? AccountRole.Trainer : null;
        if (role is null) return Forbid();

        try
        {
            var receipt = await reception.RedeemPassAsync(gymId.Value, role.Value, actorId, revision, request, cancellationToken);
            return receipt is null ? Problem(statusCode: 400, title: "El pase de ingreso no es válido, venció o ya fue utilizado.") : Ok(receipt);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("students/{studentId:int}/attempts")]
    [EndpointSummary("Registro manual de un intento de ingreso")]
    [EndpointDescription("Evalúa la ficha y la cobertura vigente del alumno y registra el resultado del intento.")]
    [ProducesResponseType<ReceptionReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionReceiptResponse>> Record([FromRoute] int studentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        AccountRole? role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin
            : User.IsInRole(nameof(AccountRole.Trainer)) ? AccountRole.Trainer : null;
        if (role is null) return Forbid();
        if (studentId <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        try
        {
            var receipt = await reception.RecordAsync(gymId.Value, role.Value, actorId, revision, studentId, cancellationToken);
            return receipt is null ? Problem(statusCode: 404, title: "No se encontró al alumno.") : Ok(receipt);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }
}
