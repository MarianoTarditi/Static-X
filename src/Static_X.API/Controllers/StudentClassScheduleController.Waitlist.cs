using System.Security.Claims;
using BLL.DTOs.Classes;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentClassScheduleController
{
    [HttpGet("{id:guid}/waitlist")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mi posición en la lista de espera")]
    [EndpointDescription("Devuelve solo la posición propia (desde 1) para una clase futura, aun con la cobertura vencida.")]
    [ProducesResponseType<ClassWaitlistPositionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> ReadWaitlistPosition([FromRoute] Guid id, CancellationToken cancellationToken) =>
        HandleWaitlistAsync((gym, actor, revision) => schedule.ReadWaitlistPositionAsync(gym, actor, revision, id, cancellationToken), cancellationToken);

    [HttpPost("{id:guid}/waitlist")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Anotarme en la lista de espera")]
    [EndpointDescription("Permite anotarse si no hay cupos para reserva directa. No envíe un cuerpo. Requiere cobertura de pagos vigente y X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> JoinWaitlist([FromRoute] Guid id, CancellationToken cancellationToken) =>
        HandleWaitlistAsync(async (gym, actor, revision) => (await schedule.JoinWaitlistAsync(gym, actor, revision, id, cancellationToken), null), cancellationToken);

    [HttpDelete("{id:guid}/waitlist")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Salir de la lista de espera")]
    [EndpointDescription("Elimina la inscripción propia antes del inicio, aun con la cobertura vencida. No envíe un cuerpo. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> LeaveWaitlist([FromRoute] Guid id, CancellationToken cancellationToken) =>
        HandleWaitlistAsync(async (gym, actor, revision) => (await schedule.LeaveWaitlistAsync(gym, actor, revision, id, cancellationToken), null), cancellationToken);

    private async Task<IActionResult> HandleWaitlistAsync(
        Func<int, string, Guid, Task<(ClassWaitlistStatus Status, ClassWaitlistPositionResponse? Position)>> operation,
        CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            var (status, position) = await operation(gymId.Value, actorId, revision);
            return status switch
            {
                ClassWaitlistStatus.Saved => position is null ? NoContent() : Ok(position),
                ClassWaitlistStatus.Invalid => Problem(statusCode: 400, title: "El identificador de la clase no es válido."),
                ClassWaitlistStatus.Forbidden => Forbid(),
                ClassWaitlistStatus.CoverageRequired => Problem(statusCode: 403, title: "Se requiere cobertura de pagos vigente."),
                ClassWaitlistStatus.ClassNotFound => Problem(statusCode: 404, title: "No se encontró la clase."),
                ClassWaitlistStatus.EntryNotFound => Problem(statusCode: 404, title: "No se encontró una inscripción vigente en la lista de espera de esta clase."),
                ClassWaitlistStatus.Closed => Problem(statusCode: 409, title: "Ya no se puede cambiar la lista de espera de esta clase."),
                ClassWaitlistStatus.AlreadyBooked => Problem(statusCode: 409, title: "Ya tiene una reserva vigente para esta clase."),
                ClassWaitlistStatus.SeatAvailable => Problem(statusCode: 409, title: "La clase tiene cupos disponibles para reserva directa."),
                _ => throw new InvalidOperationException("The class waitlist result is invalid.")
            };
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Student class waitlist request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }
}
