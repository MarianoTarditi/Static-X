using System.Security.Claims;
using BLL.DTOs.Payments;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentPaymentsController
{
    [HttpPost("fee-reminder-consent/verification")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Generar un código para verificar mi WhatsApp")]
    [ProducesResponseType<FeeReminderChallengeResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartFeeReminderVerification([FromBody] FeeReminderVerificationRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.StartFeeReminderVerificationAsync(gym.Value, actor, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Ingrese un número de WhatsApp en formato internacional."); }
        catch (InvalidOperationException)
        { return Problem(statusCode: 409, title: "Primero autorice los recordatorios de cuota."); }
    }
    [HttpGet("fee-reminder-consent")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mi autorización de recordatorios de cuota")]
    [ProducesResponseType<FeeReminderConsentResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> ReadFeeReminderConsent(CancellationToken cancellationToken) => UpdateFeeReminderConsentAsync(null, cancellationToken);

    [HttpPut("fee-reminder-consent")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Autorizar recordatorios de cuota para mi gimnasio")]
    [ProducesResponseType<FeeReminderConsentResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GrantFeeReminderConsent(CancellationToken cancellationToken) => UpdateFeeReminderConsentAsync(true, cancellationToken);

    [HttpDelete("fee-reminder-consent")]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Retirar mi autorización de recordatorios de cuota")]
    [ProducesResponseType<FeeReminderConsentResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> RevokeFeeReminderConsent(CancellationToken cancellationToken) => UpdateFeeReminderConsentAsync(false, cancellationToken);

    private async Task<IActionResult> UpdateFeeReminderConsentAsync(bool? authorize, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await payments.FeeReminderConsentAsync(gym.Value, actor, revision, authorize, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }
}
