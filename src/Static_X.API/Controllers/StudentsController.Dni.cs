using System.Security.Claims;
using BLL.DTOs.Students;
using BLL.Exceptions;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class StudentsController
{
    [HttpGet("{id:int}/dni")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar si la ficha tiene un DNI registrado")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReadStudentDni(int id, CancellationToken cancellationToken)
    {
        if (ReadDniEditorScope() is not { } scope) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "El identificador del alumno no es válido.");
        try
        {
            var configured = await students.ReadStudentDniAsync(scope.GymId, scope.Actor, scope.Revision, id, cancellationToken);
            return configured is { } value ? Ok(value) : NotFound();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("{id:int}/dni")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Cargar, corregir o quitar el DNI de una ficha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetStudentDni(int id, [FromBody] StudentDniRequest request, CancellationToken cancellationToken)
    {
        if (ReadDniEditorScope() is not { } scope) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "El identificador del alumno no es válido.");
        try
        {
            return await students.SetStudentDniAsync(scope.GymId, scope.Actor, scope.Revision, id, request, cancellationToken) switch
            {
                true => NoContent(),
                false => Problem(statusCode: 409, title: "Ese DNI ya está registrado en otra ficha del gimnasio."),
                null => NotFound()
            };
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (StudentDniUnavailableException) { return Problem(statusCode: 503, title: "La carga de DNI no está disponible en este momento."); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Ingrese un DNI de 7 u 8 dígitos."); }
    }

    private (int GymId, string Actor, Guid Revision)? ReadDniEditorScope() =>
        TryGetCurrentGymId(out var gymId) && User.FindFirstValue(ClaimTypes.NameIdentifier) is { } actor &&
        Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) ? (gymId, actor, revision) : null;
}
