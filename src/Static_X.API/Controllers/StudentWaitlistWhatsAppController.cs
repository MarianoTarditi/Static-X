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
[Route("api/student/me/waitlist-whatsapp")]
[Authorize(Roles = nameof(AccountRole.Student))]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class StudentWaitlistWhatsAppController : ControllerBase
{
    private readonly IWaitlistWhatsAppService service;
    private readonly ILogger<StudentWaitlistWhatsAppController> logger;

    public StudentWaitlistWhatsAppController(IWaitlistWhatsAppService service, ILogger<StudentWaitlistWhatsAppController> logger)
    {
        this.service = service;
        this.logger = logger;
    }

    [HttpGet]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mi autorización de avisos por WhatsApp")]
    [ProducesResponseType<WaitlistWhatsAppStatusResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Read(CancellationToken cancellationToken) =>
        ExecuteAsync(async (gym, actor, revision) => Ok(await service.ReadAsync(gym, actor, revision, cancellationToken)), cancellationToken);

    [HttpPost]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Autorizar avisos e iniciar la verificación de mi WhatsApp")]
    [EndpointDescription("Autoriza solo al gimnasio seleccionado. Devuelve un código de un uso válido por diez minutos; aún no habilita avisos. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType<WaitlistWhatsAppChallengeResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Start([FromBody] WaitlistWhatsAppStartRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync(async (gym, actor, revision) => Ok(await service.StartAsync(gym, actor, revision, request, cancellationToken)), cancellationToken);

    [HttpDelete]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Revocar mi autorización de avisos por WhatsApp")]
    [EndpointDescription("Invalida también el código pendiente, aun sin cobertura de pagos vigente. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Revoke(CancellationToken cancellationToken) =>
        ExecuteAsync(async (gym, actor, revision) => { await service.RevokeAsync(gym, actor, revision, cancellationToken); return NoContent(); }, cancellationToken);

    private async Task<IActionResult> ExecuteAsync(Func<int, string, Guid, Task<IActionResult>> operation, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return await operation(gymId.Value, actor, revision); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Autorice los avisos e ingrese un número internacional válido."); }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Waitlist WhatsApp consent request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }
}
