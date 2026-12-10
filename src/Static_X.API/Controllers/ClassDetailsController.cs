using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/classes/{id}")]
[Authorize(Roles = "GymAdmin,Trainer")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class ClassDetailsController : ControllerBase
{
    private const string Invalid = "El identificador de la clase o la paginación no son válidos.";
    private readonly IClassScheduleService schedule;

    public ClassDetailsController(IClassScheduleService schedule)
    {
        this.schedule = schedule;
    }

    [HttpGet("occupancy")]
    [EndpointSummary("Consultar la ocupación de una clase")]
    [EndpointDescription("Devuelve la capacidad, las reservas vigentes y los cupos libres, sin incluir nombres.")]
    [ProducesResponseType<ClassOccupancyResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassOccupancyResponse>> Occupancy([FromRoute] string id, CancellationToken cancellationToken)
    {
        if (SelectedStaff() is not { } scope) return Forbid();
        if (!Guid.TryParse(id, out var classId)) return DetailError(ClassDetailReadStatus.Invalid);

        var (status, detail) = await schedule.ReadOccupancyAsync(scope.GymId, scope.Role, scope.ActorId, scope.Revision,
            classId, cancellationToken);
        return detail is null ? DetailError(status) : Ok(detail);
    }

    [HttpGet("enrollees")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [EndpointSummary("Consultar los nombres de los inscriptos en una clase")]
    [EndpointDescription("Devuelve solo nombres y apellidos de inscriptos con reservas vigentes. La página predeterminada es 1; el tamaño predeterminado es 50.")]
    [ProducesResponseType<ClassEnrolleePageResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassEnrolleePageResponse>> Enrollees([FromRoute] string id, [FromQuery] string? page,
        [FromQuery] string? pageSize, CancellationToken cancellationToken)
    {
        if (SelectedStaff() is not { Role: AccountRole.GymAdmin } scope) return Forbid();
        if (!Guid.TryParse(id, out var classId) || !TryReadPage(nameof(page), page, 1, out var number) ||
            !TryReadPage(nameof(pageSize), pageSize, 50, out var size))
            return DetailError(ClassDetailReadStatus.Invalid);

        var (status, detail) = await schedule.ReadEnrolleesAsync(scope.GymId, scope.Role, scope.ActorId, scope.Revision,
            classId, new ClassEnrolleePageRequest(number, size), cancellationToken);
        return detail is null ? DetailError(status) : Ok(detail);
    }

    private (int GymId, AccountRole Role, string ActorId, Guid Revision)? SelectedStaff()
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return null;

        if (User.IsInRole(nameof(AccountRole.GymAdmin))) return (gymId.Value, AccountRole.GymAdmin, actorId, revision);
        if (User.IsInRole(nameof(AccountRole.Trainer))) return (gymId.Value, AccountRole.Trainer, actorId, revision);
        return null;
    }

    private bool TryReadPage(string key, string? input, int defaultValue, out int value)
    {
        value = defaultValue;
        return !Request.Query.TryGetValue(key, out var values) ||
            (values.Count == 1 && int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value));
    }

    private ActionResult DetailError(ClassDetailReadStatus status) => status switch
    {
        ClassDetailReadStatus.Forbidden => Forbid(),
        ClassDetailReadStatus.Invalid => Problem(statusCode: 400, title: Invalid),
        ClassDetailReadStatus.NotFound => Problem(statusCode: 404, title: "No se encontró la clase."),
        _ => throw new InvalidOperationException("The class detail read result is invalid.")
    };
}
