using System.Globalization;
using System.Security.Claims;
using BLL.DTOs.Students;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/students")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed class StudentsController : ControllerBase
{
    private readonly IStudentService students;

    public StudentsController(IStudentService students)
    {
        this.students = students;
    }

    /// <summary>Creates a student ficha in the authenticated account's gym.</summary>
    [HttpPost]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponse>> CreateStudent(CreateStudentRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        var student = await students.AddAsync(gymId, request, cancellationToken);
        return CreatedAtAction(nameof(GetStudentById), new { id = student.Id }, student);
    }

    /// <summary>Returns a student page in the session gym, optionally filtered by state and substring.</summary>
    [HttpGet]
    [ProducesResponseType<StudentListResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StudentListResponse>> GetStudents([FromQuery] StudentListRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        var result = await students.ListAsync(gymId, request, cancellationToken);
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
        if (!ModelState.IsValid)
            return ValidationProblem(title: "La solicitud contiene datos no válidos.");

        if (User.IsInRole(nameof(AccountRole.GymAdmin)))
            return Ok(await students.ListRosterAsync(gymId, AccountRole.GymAdmin, request, cancellationToken));
        if (User.IsInRole(nameof(AccountRole.Trainer)))
            return Ok(await students.ListRosterAsync(gymId, AccountRole.Trainer, request, cancellationToken));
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
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        var student = await students.FindAsync(gymId, id, cancellationToken);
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
        if (role is null) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");

        var profile = await students.FindProfileAsync(gymId, role.Value, id, cancellationToken);
        return profile is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(profile);
    }

    /// <summary>Updates only the ficha fields of an existing student in the session gym.</summary>
    [HttpPut("{id:int}")]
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

    /// <summary>Deactivates a ficha and disables its explicitly linked Student login atomically.</summary>
    [HttpPatch("{id:int}/deactivate")]
    [ProducesResponseType<StudentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentResponse>> DeactivateStudent(int id, CancellationToken cancellationToken)
    {
        if (!TryGetCurrentGymId(out var gymId)) return Forbid();
        if (id <= 0) return Problem(statusCode: 400, title: "Se requiere un identificador de alumno positivo.");
        var student = await students.DeactivateAsync(gymId, id, cancellationToken);
        return student is null
            ? NotFound(new ProblemDetails { Status = 404, Title = "No se encontró al alumno." })
            : Ok(student);
    }

    /// <summary>Reactivates a student ficha in the authenticated session gym.</summary>
    [HttpPatch("{id:int}/reactivate")]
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

}
