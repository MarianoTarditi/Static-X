using System.Globalization;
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
[Route("api/classes/{id}/waitlist")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class ClassWaitlistController : ControllerBase
{
    private readonly IClassScheduleService schedule;
    private readonly ILogger<ClassWaitlistController> logger;

    public ClassWaitlistController(IClassScheduleService schedule, ILogger<ClassWaitlistController> logger)
    {
        this.schedule = schedule;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la lista de espera de una clase")]
    [EndpointDescription("Devuelve identificadores de inscripción y nombres por orden de llegada. La página predeterminada es 1; el tamaño predeterminado es 50 y el máximo es 100. La próxima inscripción elegible es orientativa y puede estar en otra página.")]
    [ProducesResponseType<ClassWaitlistAdminPageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassWaitlistAdminPageResponse>> Read([FromRoute] string id, [FromQuery] string? page,
        [FromQuery] string? pageSize, CancellationToken cancellationToken)
    {
        if (SelectedAdmin() is not { } scope) return Forbid();
        if (!Guid.TryParse(id, out var classId) || !TryReadPage(nameof(page), page, 1, out var number) ||
            !TryReadPage(nameof(pageSize), pageSize, 50, out var size))
            return InvalidPage();

        try
        {
            var (status, queue) = await schedule.ReadAdminWaitlistAsync(scope.GymId, scope.ActorId, scope.Revision, classId,
                new ClassWaitlistAdminPageRequest(number, size), cancellationToken);
            return status switch
            {
                ClassDetailReadStatus.Found when queue is not null => Ok(queue),
                ClassDetailReadStatus.Invalid => InvalidPage(),
                ClassDetailReadStatus.Forbidden => Forbid(),
                ClassDetailReadStatus.NotFound => MissingClass(),
                _ => throw new InvalidOperationException("The administrator waitlist result is invalid.")
            };
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            return UnexpectedFailure();
        }
    }

    [HttpPost("assign")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Asignar un cupo desde la lista de espera")]
    [EndpointDescription("Asigna un cupo solo si expectedEntryId sigue siendo la primera inscripción elegible. Requiere X-CSRF-TOKEN. No asigna otro cupo al repetir una solicitud anterior.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Assign([FromRoute] string id, [FromBody] ClassWaitlistAssignmentRequest request,
        CancellationToken cancellationToken)
    {
        if (SelectedAdmin() is not { } scope) return Forbid();
        if (!Guid.TryParse(id, out var classId) || classId == Guid.Empty)
            return Problem(statusCode: 400, title: "El identificador de la clase no es válido.");

        try
        {
            var status = await schedule.AssignWaitlistAsync(scope.GymId, scope.ActorId, scope.Revision, classId, request, cancellationToken);
            return status switch
            {
                ClassWaitlistAssignmentStatus.Assigned => NoContent(),
                ClassWaitlistAssignmentStatus.Invalid => Problem(statusCode: 400, title: "El identificador de la inscripción no es válido."),
                ClassWaitlistAssignmentStatus.Forbidden => Forbid(),
                ClassWaitlistAssignmentStatus.NotFound => MissingClass(),
                ClassWaitlistAssignmentStatus.Closed => Problem(statusCode: 409, title: "Ya no se pueden asignar cupos para esta clase."),
                ClassWaitlistAssignmentStatus.Full => Problem(statusCode: 409, title: "La clase no tiene cupos disponibles."),
                ClassWaitlistAssignmentStatus.HeadChanged => Problem(statusCode: 409, title: "La lista de espera cambió o no hay una inscripción elegible."),
                _ => throw new InvalidOperationException("The administrator waitlist assignment result is invalid.")
            };
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            return UnexpectedFailure();
        }
    }

    private (int GymId, string ActorId, Guid Revision)? SelectedAdmin()
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return null;
        return (gymId.Value, actorId, revision);
    }

    private bool TryReadPage(string key, string? input, int defaultValue, out int value)
    {
        value = defaultValue;
        return !Request.Query.TryGetValue(key, out var values) ||
            (values.Count == 1 && int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value));
    }

    private ObjectResult InvalidPage() => Problem(statusCode: 400, title: "El identificador de la clase o la paginación no son válidos.");

    private ObjectResult MissingClass() => Problem(statusCode: 404, title: "No se encontró la clase.");

    private ObjectResult UnexpectedFailure()
    {
        logger.LogError("Administrator class waitlist request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
        return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
    }
}
