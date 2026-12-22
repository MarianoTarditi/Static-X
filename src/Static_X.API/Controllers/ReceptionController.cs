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

    [RequirePermission(Modules.Reception, Actions.View)]
    [HttpGet("settings/warning")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el plazo de aviso de vencimiento de recepción")]
    [ProducesResponseType<ReceptionWarningSettingsResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<ReceptionWarningSettingsResponse>> ReadWarningSettings(CancellationToken cancellationToken) =>
        ExecuteWarningSettingsAsync((gymId, role, actorId, revision) => reception.ReadWarningDaysAsync(gymId, role, actorId, revision, cancellationToken));

    [RequirePermission(Modules.Reception, Actions.Update)]
    [HttpPut("settings/warning")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Configurar el plazo de aviso de vencimiento de recepción")]
    [ProducesResponseType<ReceptionWarningSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ActionResult<ReceptionWarningSettingsResponse>> UpdateWarningSettings([FromBody] ReceptionWarningSettingsRequest request,
        CancellationToken cancellationToken) =>
        ExecuteWarningSettingsAsync((gymId, role, actorId, revision) => reception.SetWarningDaysAsync(gymId, role, actorId, revision, request, cancellationToken));

    /// <summary>Reads the staff role from the trusted principal of the selected membership.</summary>
    private AccountRole? StaffRole() => User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin
        : User.IsInRole(nameof(AccountRole.Trainer)) ? AccountRole.Trainer : null;

    private async Task<ActionResult<ReceptionWarningSettingsResponse>> ExecuteWarningSettingsAsync(
        Func<int, AccountRole, string, Guid, Task<ReceptionWarningSettingsResponse>> execute)
    {
        if (StaffRole() is not { } role ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await execute(gymId.Value, role, actorId, revision)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == "request")
        {
            return Problem(statusCode: 400, title: "El plazo de aviso debe estar entre 0 y 3 días.");
        }
    }

    [RequirePermission(Modules.Reception, Actions.View)]
    [HttpGet("report")]
    [EndpointSummary("Informe de ingresos admitidos por día y hora")]
    [EndpointDescription("Cuenta visitas admitidas, no personas únicas, por fecha y hora de Buenos Aires. Compara con el período inmediatamente anterior de igual cantidad de días e informa la variación con signo. Requiere from y to en formato YYYY-MM-DD, con 1 a 366 días inclusivos y un período anterior representable. No incluye atribución a actividades.")]
    [ProducesResponseType<ReceptionReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionReportResponse>> Report([FromQuery] ReceptionReportRequest request, CancellationToken cancellationToken)
    {
        if (StaffRole() is not { } role ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetReportAsync(gymId.Value, role, actorId, revision, request, cancellationToken));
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

    [RequirePermission(Modules.Reception, Actions.View)]
    [HttpGet("summary")]
    [EndpointSummary("Resumen de intentos de ingreso del día")]
    [EndpointDescription("Muestra la ocupación actual y resume los intentos de ingreso y los pagos vinculados no anulados del día de Buenos Aires.")]
    [ProducesResponseType<ReceptionSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionSummaryResponse>> Summary(CancellationToken cancellationToken)
    {
        if (StaffRole() is not { } role ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetSummaryAsync(gymId.Value, role, actorId, revision, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [RequirePermission(Modules.Reception, Actions.View)]
    [HttpGet("attempts")]
    [EndpointSummary("Historial de intentos de ingreso del día")]
    [EndpointDescription("Lista los intentos registrados en el gimnasio seleccionado durante la fecha actual de Buenos Aires.")]
    [ProducesResponseType<ReceptionHistoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionHistoryResponse>> History([FromQuery] ReceptionHistoryRequest request, CancellationToken cancellationToken)
    {
        if (StaffRole() is not { } role ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await reception.GetHistoryAsync(gymId.Value, role, actorId, revision, request, cancellationToken));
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

    [RequirePermission(Modules.Reception, Actions.Create)]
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

        if (StaffRole() is not { } role) return Forbid();
        if (studentId <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        try
        {
            var receipt = await reception.RecordAsync(gymId.Value, role, actorId, revision, studentId, cancellationToken);
            return receipt is null ? Problem(statusCode: 404, title: "No se encontró al alumno.") : Ok(receipt);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }
}
