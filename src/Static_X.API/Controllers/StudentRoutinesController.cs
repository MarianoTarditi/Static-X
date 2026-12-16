using System.Security.Claims;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/students/{studentId:int}/routine")]
[Authorize(Roles = nameof(AccountRole.Trainer))]
public sealed partial class StudentRoutinesController : ControllerBase
{
    private readonly IRoutineService routines;
    private readonly IRoutineAiSuggestionService suggestions;

    public StudentRoutinesController(IRoutineService routines, IRoutineAiSuggestionService suggestions)
    {
        this.routines = routines;
        this.suggestions = suggestions;
    }

    /// <summary>Reads the current routine and revision for a profile in the trainer's gym.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoutineEnvelopeResponse>> Read(int studentId, CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) || revision == Guid.Empty) return Forbid();
        var result = await routines.ReadForTrainerAsync(gym.Value, AccountRole.Trainer, actor, studentId, cancellationToken, revision);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Publishes a complete routine if the observed revision is still current.</summary>
    [HttpPut]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoutineEnvelopeResponse>> Publish(int studentId, PublishRoutineRequest request,
        CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || string.IsNullOrWhiteSpace(actor) ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) || revision == Guid.Empty) return Forbid();
        try
        {
            var result = await routines.PublishAsync(gym.Value, AccountRole.Trainer, actor, studentId, request, cancellationToken, revision);
            if (result is null) return NotFound();
            return request.ExpectedRevision is null ? CreatedAtAction(nameof(Read), new { studentId }, result) : Ok(result);
        }
        catch (RoutineRevisionConflictException)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "La rutina cambió. Vuelva a cargarla antes de publicar.");
        }
        catch (RoutineVideoUnavailableException)
        {
            return Problem(statusCode: 400, title: "Uno o más videos de ejercicios ya no están disponibles en este gimnasio.");
        }
        catch (RoutineAiSuggestionClosedException)
        {
            return Problem(statusCode: 409, type: "urn:static-x:routine-ai-suggestion-closed",
                title: "Este borrador ya fue aplicado o descartado. Generá uno nuevo.");
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            ModelState.AddModelError(nameof(request), "El contenido de la rutina no es válido.");
            return ValidationProblem(title: "La solicitud contiene datos no válidos.", modelStateDictionary: ModelState);
        }
    }
}
