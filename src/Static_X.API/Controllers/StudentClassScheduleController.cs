using BLL.DTOs.Classes;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/student/me/classes")]
[Authorize(Roles = nameof(AccountRole.Student))]
public sealed partial class StudentClassScheduleController : ControllerBase
{
    private readonly IClassScheduleService schedule;
    private readonly ILogger<StudentClassScheduleController> logger;

    public StudentClassScheduleController(IClassScheduleService schedule, ILogger<StudentClassScheduleController> logger)
    {
        this.schedule = schedule;
        this.logger = logger;
    }

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None, Order = -3000)]
    [EndpointSummary("Consultar la agenda de clases del alumno")]
    [EndpointDescription("Muestra las clases vigentes del gimnasio seleccionado. Requiere cobertura de pagos vigente y un intervalo de hasta 31 días con desfase horario explícito.")]
    [ProducesResponseType<StudentClassAgendaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<StudentClassAgendaResponse>> Read([FromQuery] ClassAgendaRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null) return Forbid();

        try
        {
            return Ok(await schedule.ReadForStudentAsync(gymId.Value, request, cancellationToken));
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: ClassScheduleController.InvalidAgenda);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            logger.LogError("Student class agenda request failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "Se produjo un error inesperado.");
        }
    }
}
