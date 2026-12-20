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
[Route("api/student/me/routines")]
[Authorize(Roles = nameof(AccountRole.Student))]
public sealed class MyRoutineController : ControllerBase
{
    private readonly IRoutineService routines;

    public MyRoutineController(IRoutineService routines)
    {
        this.routines = routines;
    }

    /// <summary>Lists only the routines of the covered student's linked profile.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<RoutineListResponse>> List(CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || string.IsNullOrWhiteSpace(actor)) return Forbid();
        var result = await routines.ListForStudentAsync(gym.Value, AccountRole.Student, actor, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    /// <summary>Reads one routine of the covered student's linked profile.</summary>
    [HttpGet("{routineId:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoutineResponse>> Read(int routineId, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || string.IsNullOrWhiteSpace(actor)) return Forbid();
        try
        {
            var result = await routines.ReadForStudentAsync(gym.Value, AccountRole.Student, actor, routineId, cancellationToken);
            return result is null ? Problem(statusCode: 404, title: "Rutina no encontrada.") : Ok(result);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    /// <summary>Reads today's marks for the student's displayed routine revision.</summary>
    [HttpGet("{routineId:int}/{revision:guid}/progress")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoutineProgressResponse>> ReadProgress(int routineId, Guid revision, CancellationToken cancellationToken)
    {
        var scope = ProgressScope();
        if (scope is not { } student) return Forbid();
        var result = await routines.ReadProgressAsync(student.Gym, AccountRole.Student, student.Actor, student.Membership, routineId, revision, cancellationToken);
        return result is null ? StaleProgress() : Ok(result);
    }

    /// <summary>Sets or clears one mark on one of the student's current routines.</summary>
    [HttpPut("{routineId:int}/{revision:guid}/progress/{day:int:min(0)}/{exercise:int:min(0)}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetCompletion(int routineId, Guid revision, int day, int exercise, RoutineCompletionRequest request, CancellationToken cancellationToken)
    {
        var scope = ProgressScope();
        if (scope is not { } student) return Forbid();
        try
        {
            return await routines.SetCompletionAsync(student.Gym, AccountRole.Student, student.Actor, student.Membership,
                routineId, revision, day, exercise, request, cancellationToken)
                ? NoContent() : Problem(statusCode: 404, title: "Ejercicio no encontrado.");
        }
        catch (RoutineRevisionConflictException) { return StaleProgress(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Los datos de progreso no son válidos."); }
    }

    private (int Gym, string Actor, Guid Membership)? ProgressScope()
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return AccountScope.TryGetGymId(User, out var gym) && gym is int id && !string.IsNullOrWhiteSpace(actor) &&
            Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var membership) && membership != Guid.Empty
            ? (id, actor, membership) : null;
    }

    private ObjectResult StaleProgress() => Problem(statusCode: 409, title: "La fecha o la rutina cambió. Actualizá la rutina.");
}
