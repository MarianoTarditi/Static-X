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
[Route("api/classes/{classId:guid}/attendance")]
[Authorize(Roles = nameof(AccountRole.Trainer))]
[RequestSizeLimit(8192)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class ClassAttendanceController : ControllerBase
{
    private readonly IClassScheduleService schedule;

    public ClassAttendanceController(IClassScheduleService schedule)
    {
        this.schedule = schedule;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la asistencia de una clase asignada")]
    [ProducesResponseType<ClassAttendancePageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Read(Guid classId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        if (SelectedTrainer() is not { } scope) return Forbid();
        if (Request.Query[nameof(page)].Count > 1 || Request.Query[nameof(pageSize)].Count > 1)
            return Problem(statusCode: 400, title: "La paginación no es válida.");
        var (status, roster) = await schedule.ReadAttendanceAsync(scope.GymId, AccountRole.Trainer, scope.ActorId, scope.Revision,
            classId, new ClassEnrolleePageRequest(page ?? 1, pageSize ?? 50), cancellationToken);
        return status switch
        {
            ClassDetailReadStatus.Found => Ok(roster),
            ClassDetailReadStatus.Forbidden => Forbid(),
            ClassDetailReadStatus.Invalid => Problem(statusCode: 400, title: "La clase o la paginación no son válidas."),
            _ => Problem(statusCode: 404, title: "No se encontró la clase.")
        };
    }

    [HttpPut("{studentId:int}")]
    [EndpointSummary("Registrar o corregir la asistencia de un alumno inscripto")]
    [EndpointDescription("Disponible desde el inicio de la clase. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Mark(Guid classId, int studentId, [FromBody] ClassAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        if (SelectedTrainer() is not { } scope) return Forbid();
        try
        {
            var result = await schedule.MarkAttendanceAsync(scope.GymId, AccountRole.Trainer, scope.ActorId, scope.Revision,
                classId, studentId, request, cancellationToken);
            return result switch
            {
                ClassScheduleWriteStatus.Saved => NoContent(),
                ClassScheduleWriteStatus.Forbidden => Forbid(),
                ClassScheduleWriteStatus.Conflict => Problem(statusCode: 409, title: "La clase todavía no comenzó."),
                ClassScheduleWriteStatus.NotFound => Problem(statusCode: 404, title: "No se encontró la clase o la inscripción."),
                _ => throw new InvalidOperationException("Unexpected attendance write result.")
            };
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Los datos de asistencia no son válidos.");
        }
    }

    private (int GymId, string ActorId, Guid Revision)? SelectedTrainer() =>
        AccountScope.TryGetGymId(User, out var gymId) && gymId is { } selected &&
        User.FindFirstValue(ClaimTypes.NameIdentifier) is { } actorId &&
        Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)
            ? (selected, actorId, revision) : null;
}
