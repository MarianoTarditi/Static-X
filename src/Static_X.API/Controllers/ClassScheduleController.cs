using System.Security.Claims;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/classes")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
[RequestSizeLimit(8192)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed partial class ClassScheduleController : ControllerBase
{
    private const string RevisionHeader = "X-Class-Revision";
    private const string Invalid = "Los datos de la clase no son válidos.";
    internal const string InvalidAgenda = "El intervalo o la paginación de la agenda no son válidos.";
    private readonly IClassScheduleService schedule;

    public ClassScheduleController(IClassScheduleService schedule)
    {
        this.schedule = schedule;
    }

    [HttpGet("attendance/report")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar asistencias por actividad")]
    [EndpointDescription("Cuenta las marcas de presente por nombre de clase y fecha de inicio en Buenos Aires. Indique un rango inclusivo de hasta 366 días.")]
    [ProducesResponseType<ClassAttendanceReportResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassAttendanceReportResponse>> AttendanceReport([FromQuery] ClassAttendanceReportRequest request,
        CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();
        try
        {
            return Ok(await schedule.ReadAttendanceReportAsync(gymId.Value, actorId, revision, request, cancellationToken));
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique las fechas desde y hasta en formato AAAA-MM-DD, en orden, con 1 a 366 días inclusivos.");
        }
    }

    [HttpGet]
    [EndpointSummary("Consultar la agenda de clases del gimnasio")]
    [EndpointDescription("Incluye las clases canceladas y sus revisiones. Indique un intervalo de hasta 31 días con desfase horario explícito.")]
    [ProducesResponseType<ClassAgendaResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassAgendaResponse>> Read([FromQuery] ClassAgendaRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null) return Forbid();

        try
        {
            return Ok(await schedule.ReadForStaffAsync(gymId.Value, request, cancellationToken));
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: InvalidAgenda);
        }
    }

    [HttpPost]
    [EndpointSummary("Programar una clase")]
    [EndpointDescription("Programa una clase en el gimnasio seleccionado. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType<ClassScheduleResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ClassScheduleResponse>> Schedule([FromBody] ClassScheduleRequest request, CancellationToken cancellationToken) =>
        WriteAsync((gymId, actorId, membershipRevision) => schedule.ScheduleAsync(gymId, actorId, membershipRevision,
            request, cancellationToken), StatusCodes.Status201Created);

    [HttpPut("{id:guid}")]
    [EndpointSummary("Reprogramar una clase")]
    [EndpointDescription("Reemplaza los datos de una clase vigente. Con reservas u ofertas vigentes, conserva el horario y un cupo suficiente. Requiere X-CSRF-TOKEN y X-Class-Revision.")]
    [ProducesResponseType<ClassScheduleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ClassScheduleResponse>> Reschedule([FromRoute] Guid id, [FromHeader(Name = RevisionHeader)] string? revision,
        [FromBody] ClassScheduleRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(revision, (gymId, actorId, membershipRevision, expected) =>
            schedule.RescheduleAsync(gymId, actorId, membershipRevision, id, expected, request, cancellationToken));

    [HttpPost("{id:guid}/cancel")]
    [EndpointSummary("Cancelar una clase")]
    [EndpointDescription("Cancela una clase y sus reservas, ofertas e inscripciones vigentes sin borrar el historial. No envíe un cuerpo. Requiere X-CSRF-TOKEN y X-Class-Revision.")]
    [ProducesResponseType<ClassScheduleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ClassScheduleResponse>> Cancel([FromRoute] Guid id, [FromHeader(Name = RevisionHeader)] string? revision,
        CancellationToken cancellationToken) =>
        ChangeAsync(revision, (gymId, actorId, membershipRevision, expected) =>
            schedule.CancelAsync(gymId, actorId, membershipRevision, id, expected, cancellationToken));

    private Task<ActionResult<ClassScheduleResponse>> ChangeAsync(string? revision,
        Func<int, string, Guid, Guid, Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)>> write) =>
        WriteAsync((gymId, actorId, membershipRevision) =>
        {
            if (Request.Headers[RevisionHeader].Count != 1 || revision is not { Length: 32 } ||
                !Guid.TryParseExact(revision, "N", out var expected) || expected == Guid.Empty)
                throw new ArgumentException("A single non-empty class revision is required.", nameof(revision));
            return write(gymId, actorId, membershipRevision, expected);
        }, StatusCodes.Status200OK);

    private async Task<ActionResult<ClassScheduleResponse>> WriteAsync(
        Func<int, string, Guid, Task<(ClassScheduleWriteStatus Status, ClassScheduleResponse? Session)>> write, int successStatus)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var membershipRevision))
            return Forbid();

        try
        {
            var (status, session) = await write(gymId.Value, actorId, membershipRevision);
            if (status == ClassScheduleWriteStatus.Saved && session is not null)
            {
                Response.Headers[RevisionHeader] = session.Revision.ToString("N");
                return StatusCode(successStatus, session);
            }

            return status switch
            {
                ClassScheduleWriteStatus.Forbidden => Forbid(),
                ClassScheduleWriteStatus.NotFound => Problem(statusCode: 404, title: "No se encontró la clase."),
                ClassScheduleWriteStatus.TrainerUnavailable => Problem(statusCode: 400, title: "El entrenador no está disponible en este gimnasio."),
                ClassScheduleWriteStatus.Overlap => Problem(statusCode: 409, title: "El entrenador ya tiene una clase programada en ese horario."),
                ClassScheduleWriteStatus.ActiveBookings => Problem(statusCode: 409,
                    title: "No se puede cambiar el horario ni reducir el cupo por debajo de las reservas y ofertas vigentes."),
                ClassScheduleWriteStatus.Conflict => Problem(statusCode: 409, title: "La clase cambió o ya fue cancelada."),
                _ => throw new InvalidOperationException("The class schedule write result is invalid.")
            };
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: Invalid);
        }
    }
}
