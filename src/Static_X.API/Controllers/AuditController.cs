using BLL.DTOs.Audit;
using BLL.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/audit")]
[Authorize(Roles = "GymAdmin,Trainer")]
[RequirePermission(Modules.Audit, Actions.View)]
public sealed class AuditController : ControllerBase
{
    private readonly IAuditService audit;
    private readonly ILogger<AuditController> logger;

    public AuditController(IAuditService audit, ILogger<AuditController> logger)
    {
        this.audit = audit;
        this.logger = logger;
    }

    [HttpGet("payments")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the fee collection audit records of the selected gym: payments, voids, tariff changes and cash closings.")]
    [ProducesResponseType<PaymentAuditPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Payments([FromQuery] PaymentAuditRequest request, CancellationToken cancellationToken) =>
        RunAsync(async gym => Ok(await audit.PaymentEntriesAsync(gym, request, cancellationToken)));

    [HttpGet("students/{studentId:int}/trace")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Rebuild how a student's fee reached its current state: original state, transformations and current state.")]
    [ProducesResponseType<StudentPaymentTraceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> StudentTrace(int studentId, CancellationToken cancellationToken) =>
        RunAsync(async gym => await audit.StudentTraceAsync(gym, studentId, cancellationToken) is { } trace
            ? Ok(trace) : NotFound(new ProblemDetails { Status = 404, Title = "No se encontró el alumno." }));

    [HttpGet("sessions")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the sessions started in the period by people of the selected gym, with their state and origin.")]
    [ProducesResponseType<SessionReportPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Sessions([FromQuery] SessionAuditRequest request, CancellationToken cancellationToken) =>
        RunAsync(async gym => Ok(await audit.SessionsAsync(gym, request, cancellationToken)));

    [HttpGet("events")]
    [AdministrativeQueryResponse]
    [EndpointSummary("List the session event log of people of the selected gym, including failed sign-ins.")]
    [ProducesResponseType<SessionEventPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Events([FromQuery] SessionEventAuditRequest request, CancellationToken cancellationToken) =>
        RunAsync(async gym => Ok(await audit.SessionEventsAsync(gym, request, cancellationToken)));

    private async Task<IActionResult> RunAsync(Func<int, Task<IActionResult>> action)
    {
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null) return Forbid();
        try { return await action(gym.Value); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Revisá el período y los filtros de la consulta."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Audit report failed.");
            return Problem(statusCode: 500, title: "No se pudo consultar la auditoría.");
        }
    }
}
