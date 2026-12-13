using System.Security.Claims;
using BLL.DTOs.Classes;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentClassScheduleController
{
    [HttpGet("bookings")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mis reservas vigentes")]
    [EndpointDescription("Muestra solo las reservas propias de clases futuras del gimnasio seleccionado, aun con la cobertura vencida. Ordena por inicio e identificador de clase. Page admite de 1 a 100000 (valor predeterminado: 1) y PageSize de 1 a 100 (valor predeterminado: 50).")]
    [ProducesResponseType<ClassBookingListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ClassBookingListResponse>> ReadBookings(
        [FromQuery] ClassBookingListRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            var bookings = await schedule.ReadBookingsAsync(gymId.Value, actorId, revision, request, cancellationToken);
            return bookings is null ? Forbid() : Ok(bookings);
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "La paginación de reservas no es válida.");
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Student class booking query failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }

    [HttpPost("{id:guid}/booking")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Reservar un lugar en una clase")]
    [EndpointDescription("Reserva un lugar para el alumno de la sesión seleccionada. No envíe un cuerpo. Requiere cobertura de pagos vigente y X-CSRF-TOKEN. Los cupos libres se reservan para la lista de espera cuando hay inscripciones elegibles.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Reserve([FromRoute] Guid id, CancellationToken cancellationToken) =>
        WriteBookingAsync((gym, actor, revision) => schedule.ReserveAsync(gym, actor, revision, id, cancellationToken),
            "No se encontró la clase.", cancellationToken);

    [HttpDelete("{id:guid}/booking")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Cancelar la reserva de una clase")]
    [EndpointDescription("Libera el lugar del alumno de la sesión seleccionada antes del inicio, aun con la cobertura vencida. No envíe un cuerpo. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> Release([FromRoute] Guid id, CancellationToken cancellationToken) =>
        WriteBookingAsync((gym, actor, revision) => schedule.ReleaseAsync(gym, actor, revision, id, cancellationToken),
            "No se encontró una reserva vigente para esta clase.", cancellationToken);

    private async Task<IActionResult> WriteBookingAsync(Func<int, string, Guid, Task<ClassBookingWriteStatus>> write,
        string notFound, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return (await write(gymId.Value, actorId, revision)) switch
            {
                ClassBookingWriteStatus.Saved => NoContent(),
                ClassBookingWriteStatus.Invalid => Problem(statusCode: 400, title: "El identificador de la clase no es válido."),
                ClassBookingWriteStatus.Forbidden => Forbid(),
                ClassBookingWriteStatus.CoverageRequired => Problem(statusCode: 403, title: "Se requiere cobertura de pagos vigente."),
                ClassBookingWriteStatus.NotFound => Problem(statusCode: 404, title: notFound),
                ClassBookingWriteStatus.Closed => Problem(statusCode: 409, title: "Ya no se puede cambiar la reserva de esta clase."),
                ClassBookingWriteStatus.Full => Problem(statusCode: 409, title: "La clase no tiene cupos disponibles."),
                ClassBookingWriteStatus.WeeklyLimitReached => Problem(statusCode: 409, title: "Alcanzó el límite de reservas de su plan para la semana de esta clase.", type: "urn:static-x:weekly-booking-limit"),
                ClassBookingWriteStatus.WaitlistPriority => Problem(statusCode: 409, title: "La lista de espera tiene prioridad para los cupos disponibles."),
                _ => throw new InvalidOperationException("The class booking write result is invalid.")
            };
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Student class booking request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }
}
