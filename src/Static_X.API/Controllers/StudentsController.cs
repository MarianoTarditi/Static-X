using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Students;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/students")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed partial class StudentsController : ControllerBase
{
    private readonly IStudentService students;

    public StudentsController(IStudentService students)
    {
        this.students = students;
    }

    [HttpGet("retention/report")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la retención de alumnos activos")]
    [EndpointDescription("Informa la retención del grupo activo al inicio del período seleccionado, cuando hay historial suficiente.")]
    [ProducesResponseType<StudentRetentionReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentRetentionReportResponse>> RetentionReport([FromQuery] StudentMovementReportRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await students.ReadRetentionAsync(gymId, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indicá un rango válido de 1 a 366 días en formato AAAA-MM-DD.");
        }
    }

    [HttpGet("movements/report")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar altas, bajas y reactivaciones por mes")]
    [EndpointDescription("Incluye movimientos registrados y la fecha de inicio del historial. Indique de 1 a 366 días inclusivos.")]
    [ProducesResponseType<StudentMovementReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentMovementReportResponse>> MovementsReport([FromQuery] StudentMovementReportRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return Ok(await students.ReadMovementsAsync(gymId, actorId, revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        {
            return Problem(statusCode: 400, title: "Indique las fechas desde y hasta en formato AAAA-MM-DD, en orden, con 1 a 366 días inclusivos.");
        }
    }

    /// <summary>Creates a student ficha in the authenticated account's gym.</summary>
    [HttpPost]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponse>> CreateStudent(CreateStudentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        // DNI rejections, conflicts and unavailability map to Spanish problems in StudentApiErrorsMiddleware.
        var student = await students.AddAsync(gymId, request, cancellationToken);
        return CreatedAtAction(nameof(GetStudentById), new { id = student.Id }, student);
    }

    /// <summary>Returns a student page in the session gym, optionally filtered by state and substring.</summary>
    [HttpGet]
    [ProducesResponseType<StudentListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StudentListResponse>> GetStudents([FromQuery] StudentListRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || !TryGetCoachingScope(out var trainer, out var revision)) return Forbid();
        var result = await students.ListAsync(gymId, request, cancellationToken, trainer, revision);
        return Ok(result);
    }

    /// <summary>Returns a filtered student roster with coverage and account admission.</summary>
    [HttpGet("roster")]
    [EndpointSummary("Listado de alumnos del gimnasio seleccionado")]
    [EndpointDescription("Incluye los datos de la ficha, la cobertura y el estado de admisión a la aplicación. La búsqueda solo consulta el nombre completo.")]
    [ProducesResponseType<StudentRosterResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<StudentRosterResponse>> GetRoster([FromQuery] StudentRosterRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        ValidateRosterStateFilter("activo");
        ValidateRosterStateFilter("paymentStatus");
        ValidateRosterStateFilter("appAccessState");
        ValidateRosterStateFilter("registered");
        ValidateRosterStateFilter("sort");
        ValidateRosterStateFilter("descending");
        ValidateRosterStateFilter("trainer");
        ValidateRosterStateFilter("routine");
        if (request.Routine is not null && request.Routine is not ("any" or "none"))
            ModelState.AddModelError("routine", "El filtro de rutina no es válido.");
        if (request.Trainer is not null && string.IsNullOrWhiteSpace(request.Trainer))
            ModelState.AddModelError("trainer", "El entrenador indicado no es válido.");
        if (!ModelState.IsValid)
            return ValidationProblem(title: "La solicitud contiene datos no válidos.");

        if (User.IsInRole(nameof(AccountRole.GymAdmin)))
            return Ok(await students.ListRosterAsync(gymId, AccountRole.GymAdmin, request, cancellationToken));
        if (User.IsInRole(nameof(AccountRole.Trainer)))
        {
            // Filtering by another trainer's assignments is a GymAdmin-only view.
            if (request.Trainer is not null || !TryGetCoachingScope(out var trainer, out var revision)) return Forbid();
            return Ok(await students.ListRosterAsync(gymId, AccountRole.Trainer, request, cancellationToken, trainer, revision));
        }
        return Forbid();
    }

    /// <summary>Rejects multiple raw values before a bound state can be used as a filter.</summary>
    private void ValidateRosterStateFilter(string key)
    {
        if (Request.Query.TryGetValue(key, out var values) &&
            (values.Count != 1 || values[0]?.Contains(',') == true))
        {
            ModelState.AddModelError(key, "El filtro admite un solo valor.");
        }
    }

    /// <summary>Finds a student in the session gym; nonpositive identifiers return 400.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentResponse>> GetStudentById(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId) || !TryGetCoachingScope(out var trainer, out var revision)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        var student = await students.FindAsync(gymId, id, cancellationToken, trainer, revision);
        return student is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(student);
    }

    /// <summary>Returns the roster projection for one exact ficha in the session gym.</summary>
    [HttpGet("{id:int}/profile")]
    [EndpointSummary("Perfil de un alumno del gimnasio seleccionado")]
    [EndpointDescription("Incluye la ficha, la cobertura y el estado de admisión, sin el historial de pagos.")]
    [ProducesResponseType<StudentProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<StudentProfileResponse>> GetStudentProfile(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        AccountRole? role = User.IsInRole(nameof(AccountRole.GymAdmin)) ? AccountRole.GymAdmin
            : User.IsInRole(nameof(AccountRole.Trainer)) ? AccountRole.Trainer : null;
        if (role is null || !TryGetCoachingScope(out var trainer, out var revision)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");

        var profile = await students.FindProfileAsync(gymId, role.Value, id, cancellationToken, trainer, revision);
        return profile is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(profile);
    }

    /// <summary>Updates only the ficha fields of an existing student in the session gym.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponse>> UpdateStudent(int id, UpdateStudentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        var student = await students.UpdateAsync(gymId, id, request, cancellationToken);
        return student is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(student);
    }

    /// <summary>Deactivates an unregistered ficha; registered students must be unenrolled instead.</summary>
    [HttpPatch("{id:int}/deactivate")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponse>> DeactivateStudent(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        try
        {
            var student = await students.DeactivateAsync(gymId, id, cancellationToken);
            return student is null
                ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
                : Ok(student);
        }
        catch (StudentRegistrationStateException) { return RegistrationConflict(true); }
    }

    /// <summary>Logically deletes an account-free ficha without removing its audit history.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteStudent(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de ficha positivo.");
        var deleted = await students.DeleteUnlinkedAsync(gymId, id, cancellationToken);
        if (deleted is null) return NotFound(new ProblemDetails { Status = 404, Title = "No se encontró la ficha." });
        if (!deleted.Value) return Conflict(new ProblemDetails { Status = 409,
            Title = "No podés eliminar una ficha asociada a una cuenta. Da de baja al alumno para conservar su historial.",
            Extensions = { ["code"] = "student_account_linked" } });
        return NoContent();
    }

    /// <summary>Unenrolls a registered student: suspends its same-gym access and deactivates its ficha, keeping its history.</summary>
    [HttpPatch("{id:int}/unenroll")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponse>> UnenrollStudent(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        try
        {
            var student = await students.UnenrollAsync(gymId, id, cancellationToken);
            return student is null
                ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
                : Ok(student);
        }
        catch (StudentRegistrationStateException) { return RegistrationConflict(false); }
    }

    /// <summary>Maps a segment mismatch to a coded Spanish conflict.</summary>
    private ObjectResult RegistrationConflict(bool registered) => Conflict(new ProblemDetails
    {
        Status = 409,
        Title = registered
            ? "El alumno ya está registrado: no podés desactivar su ficha. Dalo de baja como alumno."
            : "Esta ficha todavía no tiene un alumno registrado. Desactivá la ficha en su lugar.",
        Extensions = { ["code"] = registered ? "student_registered" : "student_not_registered" }
    });

    /// <summary>Reactivates a student ficha in the authenticated session gym.</summary>
    [HttpPatch("{id:int}/reactivate")]
    [Authorize(Roles = nameof(AccountRole.GymAdmin))]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentResponse>> ReactivateStudent(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        var student = await students.ReactivateAsync(gymId, id, cancellationToken);
        return student is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(student);
    }

    private bool TryGetCurrentGymId(out int gymId) =>
        int.TryParse(User.FindFirstValue("gym_id"), NumberStyles.None, CultureInfo.InvariantCulture, out gymId) && gymId > 0;

    private bool TryGetCoachingScope(out string? trainer, out Guid? revision)
    {
        trainer = null;
        revision = null;
        if (User.IsInRole(nameof(AccountRole.GymAdmin))) return true;
        if (!User.IsInRole(nameof(AccountRole.Trainer)) || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            string.IsNullOrWhiteSpace(actor) || actor.Length > 450 ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var selected) || selected == Guid.Empty) return false;
        trainer = actor;
        revision = selected;
        return true;
    }

}
