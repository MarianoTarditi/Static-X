using BLL.DTOs.Audit;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/platform/audit")]
[Authorize(Roles = nameof(AccountRole.SuperAdmin))]
public sealed class PlatformAuditController : ControllerBase
{
    private readonly IAuditService audit;
    private readonly ILogger<PlatformAuditController> logger;

    public PlatformAuditController(IAuditService audit, ILogger<PlatformAuditController> logger)
    {
        this.audit = audit;
        this.logger = logger;
    }

    [HttpGet("sessions")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the sessions started in the period on the whole platform.")]
    [ProducesResponseType<SessionReportPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Sessions([FromQuery] SessionAuditRequest request, CancellationToken cancellationToken) =>
        RunAsync(async () => Ok(await audit.SessionsAsync(null, request, cancellationToken)));

    [HttpGet("events")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the session event log of the whole platform, including sign-ins with emails that match no person.")]
    [ProducesResponseType<SessionEventPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Events([FromQuery] SessionEventAuditRequest request, CancellationToken cancellationToken) =>
        RunAsync(async () => Ok(await audit.SessionEventsAsync(null, request, cancellationToken)));

    private async Task<IActionResult> RunAsync(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Revisá el período y los filtros de la consulta."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Platform audit report failed.");
            return Problem(statusCode: 500, title: "No se pudo consultar la auditoría.");
        }
    }
}
