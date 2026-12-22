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
[Route("api/students/{studentId:int}/routines")]
[Authorize(Roles = "GymAdmin,Trainer")]
public sealed class StudentRoutinesController : ControllerBase
{
    private readonly IRoutineService routines;

    public StudentRoutinesController(IRoutineService routines)
    {
        this.routines = routines;
    }

    /// <summary>Lists the routines of a profile in the selected staff member's (GymAdmin or Trainer) gym.</summary>
    [RequirePermission(Modules.Routines, Actions.View)]
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoutineListResponse>> List(int studentId, CancellationToken cancellationToken)
    {
        if (StaffScope() is not { } scope) return Forbid();
        var result = await routines.ListForTrainerAsync(scope.Gym, scope.Role, scope.Actor, studentId, cancellationToken, scope.Membership);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Reads one routine and its revision for a profile in the selected staff member's gym.</summary>
    [RequirePermission(Modules.Routines, Actions.View)]
    [HttpGet("{routineId:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoutineResponse>> Read(int studentId, int routineId, CancellationToken cancellationToken)
    {
        if (StaffScope() is not { } scope) return Forbid();
        var result = await routines.ReadForTrainerAsync(scope.Gym, scope.Role, scope.Actor, studentId, routineId, cancellationToken, scope.Membership);
        return result is null ? NotFound() : Ok(result);
    }

    /// <summary>Creates a new named routine for the profile.</summary>
    [RequirePermission(Modules.Routines, Actions.Create)]
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ActionResult<RoutineResponse>> Create(int studentId, PublishRoutineRequest request, CancellationToken cancellationToken) =>
        Write(request, async scope =>
        {
            var result = await routines.CreateAsync(scope.Gym, scope.Role, scope.Actor, studentId, request, cancellationToken, scope.Membership);
            return result is null ? NotFound() : CreatedAtAction(nameof(Read), new { studentId, routineId = result.Id }, result);
        });

    /// <summary>Replaces a complete routine if the observed revision is still current.</summary>
    [RequirePermission(Modules.Routines, Actions.Update)]
    [HttpPut("{routineId:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ActionResult<RoutineResponse>> Replace(int studentId, int routineId, PublishRoutineRequest request, CancellationToken cancellationToken) =>
        Write(request, async scope =>
        {
            var result = await routines.ReplaceAsync(scope.Gym, scope.Role, scope.Actor, studentId, routineId, request, cancellationToken, scope.Membership);
            return result is null ? NotFound() : Ok(result);
        });

    /// <summary>Deletes one routine with its content and progress marks.</summary>
    [RequirePermission(Modules.Routines, Actions.Delete)]
    [HttpDelete("{routineId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int studentId, int routineId, CancellationToken cancellationToken)
    {
        if (StaffScope() is not { } scope) return Forbid();
        try
        {
            return await routines.DeleteAsync(scope.Gym, scope.Role, scope.Actor, studentId, routineId, cancellationToken, scope.Membership)
                ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Runs a publication and maps business conflicts and validation errors to Spanish problem responses.</summary>
    private async Task<ActionResult<RoutineResponse>> Write(PublishRoutineRequest request, Func<(int Gym, AccountRole Role, string Actor, Guid Membership), Task<ActionResult<RoutineResponse>>> action)
    {
        if (StaffScope() is not { } scope) return Forbid();
        try
        {
            return await action(scope);
        }
        catch (RoutineRevisionConflictException)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "La rutina cambió. Volvé a cargarla antes de publicar.");
        }
        catch (RoutineNameConflictException)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "El alumno ya tiene otra rutina con ese nombre.", type: "urn:static-x:routine-name-taken");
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

    /// <summary>Resolves the selected gym, actor, membership revision and tenant staff role from the session.</summary>
    private (int Gym, AccountRole Role, string Actor, Guid Membership)? StaffScope()
    {
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) || revision == Guid.Empty ||
            TenantStaffRole() is not { } role) return null;
        return (gym.Value, role, actor, revision);
    }

    /// <summary>Returns the selected tenant staff role (GymAdmin or Trainer), ignoring the separate platform role claim.</summary>
    private AccountRole? TenantStaffRole()
    {
        var tenant = User.FindAll(ClaimTypes.Role).Where(c => c.Value != nameof(AccountRole.SuperAdmin)).ToArray();
        if (tenant.Length != 1 || !AccountRole.TryParse(tenant[0].Value, null, out var role)) return null;
        return (role == AccountRole.GymAdmin || role == AccountRole.Trainer) ? role : null;
    }
}
