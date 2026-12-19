using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/trainers")]
[Authorize(Roles = "GymAdmin")]
public sealed class TrainersController : ControllerBase
{
    private readonly IAccountService accounts;
    private readonly ILogger<TrainersController> logger;

    public TrainersController(IAccountService accounts, ILogger<TrainersController> logger)
    {
        this.accounts = accounts;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("List all Trainer accounts in the authenticated administrator's gym.")]
    [ProducesResponseType<TrainerListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<TrainerListResponse>> List([FromQuery] TrainerListRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorGym(out var gymId)) return Forbid();
        try { return Ok(await accounts.ListTrainersAsync(gymId, AccountRole.GymAdmin, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La consulta de entrenadores no es válida."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Trainer query failed.");
            return Problem(statusCode: 500, title: "No se pudo consultar a los entrenadores.");
        }
    }

    [HttpPatch("{accountId}/deactivate")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Disable a same-gym Trainer and invalidate existing application cookies.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> Deactivate(string accountId, CancellationToken cancellationToken) =>
        SetEnabledAsync(accountId, false, cancellationToken);

    [HttpPatch("{accountId}/reactivate")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Re-enable a same-gym Trainer without restoring old cookies or changing credentials.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public Task<IActionResult> Reactivate(string accountId, CancellationToken cancellationToken) =>
        SetEnabledAsync(accountId, true, cancellationToken);


    [HttpPatch("{accountId}/name")]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Set the first and last name of a same-gym Trainer whose person belongs to no other gym.")]
    [ProducesResponseType<PersonNameResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> SetName(string accountId, [FromBody] PersonNameRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetActorGym(out var gymId)) return Forbid();
        try
        {
            return await accounts.SetTrainerNameAsync(gymId, AccountRole.GymAdmin, accountId, request, cancellationToken) switch
            {
                PersonNameUpdateStatus.Updated => Ok(new PersonNameResponse(request.FirstName!.Trim(), request.LastName!.Trim())),
                PersonNameUpdateStatus.SharedPerson => Conflict(new ProblemDetails
                {
                    Status = 409,
                    Title = "La persona pertenece a otro gimnasio y no podés editar su nombre.",
                    Extensions = { ["code"] = "person_shared" }
                }),
                _ => NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al entrenador." })
            };
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Ingresá nombre y apellido válidos de hasta 100 caracteres."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Trainer name change failed.");
            return Problem(statusCode: 500, title: "No se pudo actualizar el nombre del entrenador.");
        }
    }
    private async Task<IActionResult> SetEnabledAsync(string accountId, bool enabled, CancellationToken cancellationToken)
    {
        if (!TryGetActorGym(out var gymId)) return Forbid();
        try
        {
            return await accounts.SetTrainerEnabledAsync(gymId, AccountRole.GymAdmin, accountId, enabled, cancellationToken)
                ? NoContent() : NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al entrenador." });
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "La solicitud del entrenador no es válida."); }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Trainer state change failed.");
            return Problem(statusCode: 500, title: "No se pudo cambiar el estado del entrenador.");
        }
    }

    private bool TryGetActorGym(out int gymId)
    {
        return int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out gymId) && gymId > 0 &&
            User.FindFirstValue(ClaimTypes.Role) == nameof(AccountRole.GymAdmin);
    }
}
