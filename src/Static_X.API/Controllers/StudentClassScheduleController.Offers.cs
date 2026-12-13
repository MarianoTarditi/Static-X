using System.Security.Claims;
using BLL.DTOs.Classes;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentClassScheduleController
{
    [HttpGet("{id:guid}/waitlist/offer")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mi oferta de cupo")]
    [ProducesResponseType<ClassWaitlistOfferResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> ReadWaitlistOffer([FromRoute] Guid id, CancellationToken cancellationToken) =>
        HandleOfferAsync((gym, actor, revision) => schedule.ReadWaitlistOfferAsync(gym, actor, revision, id, cancellationToken), cancellationToken);

    [HttpPost("{id:guid}/waitlist/offers/{offerId:guid}/confirm")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Confirmar mi oferta de cupo")]
    [EndpointDescription("Confirma la oferta exacta antes de su vencimiento y del inicio de la clase. Requiere cobertura vigente y X-CSRF-TOKEN. No envíe un cuerpo.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> ConfirmWaitlistOffer([FromRoute] Guid id, [FromRoute] Guid offerId, CancellationToken cancellationToken) =>
        HandleOfferAsync(async (gym, actor, revision) =>
            (await schedule.ConfirmWaitlistOfferAsync(gym, actor, revision, id, offerId, cancellationToken), null), cancellationToken);

    [HttpPost("{id:guid}/waitlist/offers/{offerId:guid}/decline")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Rechazar mi oferta de cupo")]
    [EndpointDescription("Libera la oferta y cierra la inscripción propia, aun con cobertura vencida. Requiere X-CSRF-TOKEN. No envíe un cuerpo.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> DeclineWaitlistOffer([FromRoute] Guid id, [FromRoute] Guid offerId, CancellationToken cancellationToken) =>
        HandleOfferAsync(async (gym, actor, revision) =>
            (await schedule.DeclineWaitlistOfferAsync(gym, actor, revision, id, offerId, cancellationToken), null), cancellationToken);

    private async Task<IActionResult> HandleOfferAsync(
        Func<int, string, Guid, Task<(ClassWaitlistOfferStatus Status, ClassWaitlistOfferResponse? Offer)>> operation,
        CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try
        {
            var (status, offer) = await operation(gymId.Value, actorId, revision);
            return status switch
            {
                ClassWaitlistOfferStatus.Saved => offer is null ? NoContent() : Ok(offer),
                ClassWaitlistOfferStatus.Invalid => Problem(statusCode: 400, title: "El identificador de la clase o de la oferta no es válido."),
                ClassWaitlistOfferStatus.Forbidden => Forbid(),
                ClassWaitlistOfferStatus.CoverageRequired => Problem(statusCode: 403, title: "Se requiere cobertura de pagos vigente."),
                ClassWaitlistOfferStatus.NotFound => Problem(statusCode: 404, title: "No se encontró una oferta para esta clase."),
                ClassWaitlistOfferStatus.Closed => Problem(statusCode: 409, title: "La oferta ya no está disponible."),
                ClassWaitlistOfferStatus.Conflict => Problem(statusCode: 409, title: "El cupo de la clase cambió. Actualice la información."),
                ClassWaitlistOfferStatus.WeeklyLimitReached => Problem(statusCode: 409, title: "Alcanzó el límite de reservas de su plan para la semana de esta clase.", type: "urn:static-x:weekly-booking-limit"),
                _ => throw new InvalidOperationException("The class offer result is invalid.")
            };
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Student class offer request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }
}
