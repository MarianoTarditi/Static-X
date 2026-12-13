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
[Route("api/trainer/me/classes")]
[Authorize(Roles = nameof(AccountRole.Trainer))]
public sealed class TrainerAgendaController : ControllerBase
{
    private readonly IClassScheduleService schedule;

    public TrainerAgendaController(IClassScheduleService schedule)
    {
        this.schedule = schedule;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar las clases asignadas al entrenador")]
    [ProducesResponseType<ClassAgendaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ClassAgendaResponse>> Read([FromQuery] ClassAgendaRequest request, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } trainerId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();

        try
        {
            var agenda = await schedule.ReadForTrainerAsync(gymId.Value, trainerId, revision, request, cancellationToken);
            return agenda is null ? Forbid() : Ok(agenda);
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: ClassScheduleController.InvalidAgenda);
        }
    }
}
