using System.Security.Claims;
using BLL.DTOs.Reception;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/reception")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed partial class ReceptionController : ControllerBase
{
    private readonly IReceptionService reception;

    public ReceptionController(IReceptionService reception)
    {
        this.reception = reception;
    }

    [HttpGet("settings/grace-period")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar los días de gracia de recepción")]
    [ProducesResponseType<ReceptionGraceSettingsResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<ReceptionGraceSettingsResponse>> ReadGracePeriod(CancellationToken cancellationToken) =>
        ExecuteGraceSettingsAsync((gymId, actorId, revision) => reception.ReadGraceDaysAsync(gymId, actorId, revision, cancellationToken));

    [HttpPut("settings/grace-period")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Configurar los plazos de gracia y aviso de recepción")]
    [ProducesResponseType<ReceptionGraceSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReceptionGraceSettingsResponse>> UpdateGracePeriod([FromBody] ReceptionGraceSettingsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteGraceSettingsAsync((gymId, actorId, revision) => reception.SetGraceDaysAsync(gymId, actorId, revision, request, cancellationToken));

    private async Task<ActionResult<ReceptionGraceSettingsResponse>> ExecuteGraceSettingsAsync(
        Func<int, string, Guid, Task<ReceptionGraceSettingsResponse>> execute)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await execute(gymId.Value, actorId, revision)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == "request")
        {
            return Problem(statusCode: 400, title: "Los días de gracia deben ser cero y el plazo de aviso debe estar entre 0 y 3 días.");
        }
    }

    [HttpPost("students/{studentId:int}/exceptions")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Autorizar un ingreso excepcional por cuota vencida")]
    [ProducesResponseType<ReceptionReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReceptionReceiptResponse>> RecordException(int studentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        if (studentId <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        try
        {
            var receipt = await reception.RecordExceptionAsync(gymId.Value, actorId, revision, studentId, cancellationToken);
            return receipt is null ? Problem(statusCode: 409, title: "Las excepciones de ingreso están deshabilitadas. Se requiere una cuota mensual vigente.") : Ok(receipt);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("attempts/{attemptId:long}/payments/{paymentId:long}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Vincular un pago registrado a un intento de ingreso rechazado")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> LinkPayment(long attemptId, long paymentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        if (attemptId <= 0 || paymentId <= 0)
            return Problem(statusCode: 400, title: "Se requieren identificadores de intento y pago positivos.");

        var role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin : AccountRole.Trainer;
        try
        {
            return await reception.LinkPaymentAsync(gymId.Value, role, actorId, revision, attemptId, paymentId, cancellationToken) switch
            {
                ReceptionPaymentLinkStatus.Linked => NoContent(),
                ReceptionPaymentLinkStatus.NotFound => Problem(statusCode: 404, title: "No se encontró el intento y el pago para la misma ficha."),
                ReceptionPaymentLinkStatus.Conflict => Problem(statusCode: 409, title: "No se puede vincular el pago al intento seleccionado."),
                _ => throw new InvalidOperationException("Unexpected reception payment link status.")
            };
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpGet("report")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [EndpointSummary("Informe de ingresos admitidos por día y hora")]
    [EndpointDescription("Cuenta visitas admitidas, no personas únicas, por fecha y hora de Buenos Aires. Compara con el período inmediatamente anterior de igual cantidad de días e informa la variación con signo. Requiere from y to en formato YYYY-MM-DD, con 1 a 366 días inclusivos y un período anterior representable. No incluye ocupación ni atribución a actividades.")]
    [ProducesResponseType<ReceptionReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionReportResponse>> Report([FromQuery] ReceptionReportRequest request, CancellationToken cancellationToken)
    {
        if (!User.IsInRole(nameof(AccountRole.GymAdmin)) ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetReportAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: "Indique las fechas desde y hasta en formato AAAA-MM-DD, en orden, con 1 a 366 días inclusivos y un período anterior válido desde el año 0001.");
        }
    }

    [HttpGet("summary")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [EndpointSummary("Resumen de intentos de ingreso del día")]
    [EndpointDescription("Muestra la ocupación actual y resume los intentos de ingreso y los pagos vinculados no anulados del día de Buenos Aires.")]
    [ProducesResponseType<ReceptionSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionSummaryResponse>> Summary(CancellationToken cancellationToken)
    {
        if (!User.IsInRole(nameof(AccountRole.GymAdmin)) ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetSummaryAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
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
