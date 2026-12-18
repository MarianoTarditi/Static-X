using System.Security.Claims;
using BLL.DTOs.Gyms;
using BLL.DTOs.Payments;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/gym/settings/plans")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
public sealed class GymPlansController : ControllerBase
{
    private readonly IGymService gyms;

    public GymPlansController(IGymService gyms)
    {
        this.gyms = gyms;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar los planes del gimnasio seleccionado")]
    [ProducesResponseType<IReadOnlyList<GymPlanResponse>>(StatusCodes.Status200OK)]
    public Task<IActionResult> List(CancellationToken ct, long afterId = 0, bool includeArchived = false) =>
        ExecuteAsync(async (gymId, actor, revision) => Ok(await gyms.ListPlansAsync(gymId, actor, revision, afterId, includeArchived, ct)));

    [HttpGet("{planId:long}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar un plan del gimnasio seleccionado")]
    [ProducesResponseType<GymPlanResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Get(long planId, CancellationToken ct) => ExecuteAsync(async (gymId, actor, revision) =>
        await gyms.ReadPlanAsync(gymId, actor, revision, planId, ct) is { } plan ? Ok(plan) : NotFound());

    [HttpPost]
    [AdministrativeQueryResponse]
    [EndpointSummary("Crear un plan para el gimnasio seleccionado")]
    [ProducesResponseType<GymPlanResponse>(StatusCodes.Status201Created)]
    public Task<IActionResult> Create([FromBody] GymPlanRequest request, CancellationToken ct) => SaveAsync(null, request, ct);

    [HttpPut("{planId:long}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Editar un plan activo")]
    [ProducesResponseType<GymPlanResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> Update(long planId, [FromBody] GymPlanRequest request, CancellationToken ct) => SaveAsync(planId, request, ct);

    [HttpDelete("{planId:long}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Archivar un plan sin quitar las asignaciones existentes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Archive(long planId, CancellationToken ct) => ExecuteAsync(async (gymId, actor, revision) =>
        ChangeResult(await gyms.ArchivePlanAsync(gymId, actor, revision, planId, ct)));

    [HttpGet("/api/students/{studentId:int}/plan")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el plan asignado a la ficha")]
    [ProducesResponseType<StudentGymPlanResponse>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetAssignment(int studentId, CancellationToken ct) => ExecuteAsync(async (gymId, actor, revision) =>
        await gyms.ReadStudentPlanAsync(gymId, actor, revision, studentId, ct) is { } selection ? Ok(selection) : NotFound());

    [HttpPut("/api/students/{studentId:int}/plan/{planId:long}")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Asignar un plan a la ficha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> Assign(int studentId, long planId, CancellationToken ct) => ExecuteAsync(async (gymId, actor, revision) =>
        ChangeResult(await gyms.SetStudentPlanAsync(gymId, actor, revision, studentId, planId, ct)));

    [HttpDelete("/api/students/{studentId:int}/plan")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Quitar el plan asignado a la ficha")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> ClearAssignment(int studentId, CancellationToken ct) => ExecuteAsync(async (gymId, actor, revision) =>
        ChangeResult(await gyms.SetStudentPlanAsync(gymId, actor, revision, studentId, null, ct)));

    private Task<IActionResult> SaveAsync(long? planId, GymPlanRequest request, CancellationToken ct) =>
        ExecuteAsync(async (gymId, actor, revision) =>
        {
            var (status, plan) = await gyms.SavePlanAsync(gymId, actor, revision, planId, request, ct);
            if (plan is null) return ChangeResult(status);
            return planId is null ? CreatedAtAction(nameof(Get), new { planId = plan.Id }, plan) : Ok(plan);
        });

    private IActionResult ChangeResult(GymPlanChangeStatus status) => status switch
    {
        GymPlanChangeStatus.Applied => NoContent(),
        GymPlanChangeStatus.NotFound => NotFound(),
        GymPlanChangeStatus.Archived => Problem(statusCode: 409, title: "El plan está archivado."),
        _ => throw new InvalidOperationException("Unexpected gym plan operation result.")
    };

    private async Task<IActionResult> ExecuteAsync(Func<int, string, Guid, Task<IActionResult>> action)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actor ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)) return Forbid();
        try { return await action(gymId.Value, actor, revision); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Los datos del plan o de la ficha no son válidos."); }
    }
}
