using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/student/me")]
[Authorize(Roles = "Student")]
[PaymentApi]
public sealed partial class StudentPaymentsController : ControllerBase
{
    private readonly IPaymentService payments;
    public StudentPaymentsController(IPaymentService payments) { this.payments = payments; }
    private int Gym => int.Parse(User.FindFirstValue("gym_id")!, CultureInfo.InvariantCulture);
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [AllowWithoutPayment]
    [HttpGet("payments/{paymentId:long}/receipt")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mi comprobante de pago para imprimir")]
    [ProducesResponseType<PaymentReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentReceiptResponse>> Receipt(long paymentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        if (paymentId <= 0) return Problem(statusCode: 400, title: "El número de comprobante no es válido.");
        var receipt = await payments.ReadReceiptAsync(gymId.Value, AccountRole.Student, actorId, revision, paymentId, cancellationToken);
        if (receipt is null) return Problem(statusCode: 404, title: "No se encontró el comprobante.");
        return Ok(receipt);
    }

    /// <summary>Returns only the ficha explicitly linked to the authenticated Student account.</summary>
    [AllowWithoutPayment]
    [HttpGet("profile")]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        var result = await payments.OwnProfileAsync(Gym, AccountRole.Student, Actor, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Returns own live coverage independently of cookie issuance or account enablement.</summary>
    [AllowWithoutPayment]
    [HttpGet("coverage")]
    public async Task<IActionResult> Coverage(CancellationToken cancellationToken)
    {
        var result = await payments.OwnCoverageAsync(Gym, AccountRole.Student, Actor, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Returns own ledger without internal void reason or operator information.</summary>
    [AllowWithoutPayment]
    [HttpGet("payments")]
    public async Task<IActionResult> History([FromQuery] PaymentListRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.HistoryAsync(Gym, AccountRole.Student, Actor, null, request, cancellationToken));

    /// <summary>Returns how many payments the own ledger holds, so the app can paginate it.</summary>
    [AllowWithoutPayment]
    [HttpGet("payments/count")]
    [ProducesResponseType<PaymentHistoryCountResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> HistoryCount(CancellationToken cancellationToken) =>
        Ok(new PaymentHistoryCountResponse(await payments.OwnHistoryCountAsync(Gym, AccountRole.Student, Actor, cancellationToken)));
}
