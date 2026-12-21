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
[Route("api/payments")]
[Authorize(Roles = "GymAdmin,Trainer")]
[PaymentApi]
public sealed partial class PaymentsController : ControllerBase
{
    private readonly IPaymentService payments;
    public PaymentsController(IPaymentService payments) { this.payments = payments; }

    private int Gym => int.Parse(User.FindFirstValue("gym_id")!, CultureInfo.InvariantCulture);
    private AccountRole Role => AccountRole.Parse(User.FindFirstValue(ClaimTypes.Role)!, null);
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [RequirePermission(Modules.Payments, Actions.View)]
    [HttpGet("{paymentId:long}/receipt")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar un comprobante de pago para imprimir")]
    [ProducesResponseType<PaymentReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PaymentReceiptResponse>> Receipt(long paymentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        if (paymentId <= 0) return Problem(statusCode: 400, title: "El número de comprobante no es válido.");
        var receipt = await payments.ReadReceiptAsync(gymId.Value, Role, actorId, revision, paymentId, cancellationToken);
        if (receipt is null) return Problem(statusCode: 404, title: "No se encontró el comprobante.");
        return Ok(receipt);
    }

    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpGet("cash/closings")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el historial de cierres de caja")]
    [EndpointDescription("Devuelve los cierres del gimnasio seleccionado, del más reciente al más antiguo, con sus importes originales.")]
    [ProducesResponseType<CashClosingPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CashClosingPageResponse>> CashClosingHistory([FromQuery] CashClosingHistoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.CashClosingHistoryAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "La página o el tamaño de página no son válidos.");
        }
    }

    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpPost("cash/close")]
    [RequestSizeLimit(8192)]
    [AdministrativeQueryResponse]
    [EndpointSummary("Confirmar el cierre de caja")]
    [EndpointDescription("Guarda el efectivo contado y los totales del día. Indique una explicación si hay diferencia. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType<CashClosingResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CashClosingResponse>> CloseCash([FromBody] CashClosingRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.CloseCashAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique los datos del cierre y una explicación si el efectivo contado no coincide.");
        }
    }

    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpGet("cash/preview")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la vista previa de caja")]
    [EndpointDescription("Suma los pagos registrados hoy en Buenos Aires por medio de pago e informa los anulados por separado.")]
    [ProducesResponseType<CashPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CashPreviewResponse>> CashPreview(CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try
        {
            return Ok(await payments.CashPreviewAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, cancellationToken));
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    /// <summary>Returns today's or the latest registrations for the live selected administrator, without inferred payment channels.</summary>
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpGet("recent")]
    [EndpointSummary("Últimos pagos registrados")]
    [EndpointDescription("Lista los pagos registrados en el gimnasio seleccionado, incluidos los anulados: con scope=today (predeterminado) solo los del día actual de Buenos Aires; con scope=latest los más recientes de cualquier día. No indica el canal de registro.")]
    [ProducesResponseType<RecentPaymentPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Recent([FromQuery] RecentPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!User.IsInRole(nameof(AccountRole.GymAdmin)) ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        return Ok(await payments.RecentAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken));
    }

    /// <summary>Returns active same-gym coverage counts and estimated remaining-month renewals, not debt.</summary>
    [RequirePermission(Modules.Payments, Actions.View)]
    [HttpGet("summary")]
    [ProducesResponseType<PaymentSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Summary(CancellationToken cancellationToken) =>
        Ok(await payments.SummaryAsync(Gym, Role, cancellationToken));

    /// <summary>Returns inclusive paid-on collections and separate void totals without personal details.</summary>
    [Authorize(Roles = "GymAdmin")]
    [HttpGet("collections")]
    [ProducesResponseType<PaymentCollectionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Collections([FromQuery] PaymentCollectionRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.CollectionsAsync(Gym, Role, request, cancellationToken));

    /// <summary>Returns monthly collections and an equal-length prior-period comparison.</summary>
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [HttpGet("collections/report")]
    [EndpointSummary("Consultar el reporte mensual de cobros")]
    [EndpointDescription("Agrupa por fecha del comprobante y medio de pago, con los pagos anulados separados. Compara con el período inmediatamente anterior de igual duración.")]
    [ProducesResponseType<PaymentCollectionsReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CollectionsReport([FromQuery] PaymentCollectionRequest request, CancellationToken cancellationToken)
    {
        if (!User.IsInRole(nameof(AccountRole.GymAdmin)) ||
            !AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        return Ok(await payments.CollectionsReportAsync(gymId.Value, AccountRole.GymAdmin, actorId, revision, request, cancellationToken));
    }

    /// <summary>Returns a filtered page of the selected gym's payment transactions.</summary>
    [Authorize(Roles = "GymAdmin")]
    [HttpGet("transactions")]
    [ProducesResponseType<PaymentTransactionPageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Transactions([FromQuery] PaymentTransactionRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.TransactionsAsync(Gym, Role, request, cancellationToken));

    /// <summary>Lists same-gym student coverage with bounded name and status filters.</summary>
    [RequirePermission(Modules.Payments, Actions.View)]
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] PaymentListRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.ListAsync(Gym, Role, request, cancellationToken));

    /// <summary>Returns immutable effective-date tariffs including tomorrow's pending price.</summary>
    [RequirePermission(Modules.Payments, Actions.View)]
    [HttpGet("prices")]
    public async Task<IActionResult> Prices(CancellationToken cancellationToken) => Ok(await payments.PricesAsync(Gym, Role, cancellationToken));

    /// <summary>Sets the initial tariff or schedules tomorrow's immutable tariff in ARS cents.</summary>
    [Authorize(Roles = "GymAdmin")]
    [HttpPost("prices")]
    public async Task<IActionResult> SetPrice(SetPassPriceRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.SetPriceAsync(Gym, Role, Actor, request, cancellationToken));

    /// <summary>Previews trusted price and coverage without writing a payment.</summary>
    [RequirePermission(Modules.Payments, Actions.Create)]
    [HttpPost("students/{studentId:int}/preview")]
    public async Task<IActionResult> Preview(int studentId, PaymentPreviewRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.PreviewAsync(Gym, Role, Actor, studentId, request, cancellationToken));

    /// <summary>Confirms a protected preview idempotently and returns its current void state.</summary>
    [RequirePermission(Modules.Payments, Actions.Create)]
    [HttpPost("students/{studentId:int}")]
    public async Task<IActionResult> Register(int studentId, RegisterPaymentRequest request, CancellationToken cancellationToken)
    {
        var result = await payments.RegisterAsync(Gym, Role, Actor, studentId, request, cancellationToken);
        return CreatedAtAction(nameof(History), new { studentId }, result);
    }

    /// <summary>Returns a deterministic page of the student's complete manual payment history.</summary>
    [RequirePermission(Modules.Payments, Actions.View)]
    [HttpGet("students/{studentId:int}")]
    public async Task<IActionResult> History(int studentId, [FromQuery] PaymentListRequest request, CancellationToken cancellationToken) =>
        Ok(await payments.HistoryAsync(Gym, Role, Actor, studentId, request, cancellationToken));

    /// <summary>Voids only the latest nonvoid payment while retaining its original ledger terms.</summary>
    [Authorize(Roles = "GymAdmin")]
    [HttpPost("students/{studentId:int}/{paymentId:long}/void")]
    public async Task<IActionResult> Void(int studentId, long paymentId, VoidPaymentRequest request, CancellationToken cancellationToken) =>
        await payments.VoidAsync(Gym, Role, Actor, studentId, paymentId, request, cancellationToken) ? NoContent() : NotFound();
}
