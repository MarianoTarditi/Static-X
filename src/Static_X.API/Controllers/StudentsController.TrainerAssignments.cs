using System.Security.Claims;
using BLL.DTOs.Students;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentsController
{
    [HttpGet("{studentId:int}/trainer")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el entrenador asignado a la ficha")]
    [ProducesResponseType<StudentTrainerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetTrainerAssignment(int studentId, CancellationToken ct) =>
        ExecuteAssignmentAsync(async (gym, actor, revision) =>
            await students.ReadTrainerAssignmentAsync(gym, actor, revision, studentId, ct) is { } result
                ? Ok(result) : AssignmentNotFound());

    [HttpPut("{studentId:int}/trainer")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Asignar o cambiar el entrenador de la ficha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> PutTrainerAssignment(int studentId, [FromBody] AssignTrainerRequest request, CancellationToken ct) =>
        ExecuteAssignmentAsync(async (gym, actor, revision) =>
            await students.AssignTrainerAsync(gym, actor, revision, studentId, request, ct) ? NoContent() : AssignmentNotFound());

    [HttpDelete("{studentId:int}/trainer")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Quitar el entrenador asignado a la ficha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> DeleteTrainerAssignment(int studentId, CancellationToken ct) =>
        ExecuteAssignmentAsync(async (gym, actor, revision) =>
            await students.ClearTrainerAssignmentAsync(gym, actor, revision, studentId, ct) ? NoContent() : AssignmentNotFound());

    private async Task<IActionResult> ExecuteAssignmentAsync(Func<int, string, Guid, Task<IActionResult>> action)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return await action(gymId, actor, revision); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "El identificador de alumno o entrenador no es válido."); }
    }

    private ObjectResult AssignmentNotFound() => Problem(statusCode: 404, title: "No se encontró una ficha o un entrenador disponible en este gimnasio.");
}
