using System.Security.Claims;
using BLL.DTOs.Gyms;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/gym/settings/profile")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class GymSettingsController : ControllerBase
{
    private readonly IGymService gyms;
    private readonly ILogger<GymSettingsController> logger;

    public GymSettingsController(IGymService gyms, ILogger<GymSettingsController> logger)
    {
        this.gyms = gyms;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consulta del perfil del gimnasio seleccionado")]
    [EndpointDescription("Devuelve los datos configurados. Si no hay nombre visible, devuelve el nombre registrado como nombre efectivo.")]
    [ProducesResponseType<GymProfileSettingsResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<GymProfileSettingsResponse>> Get(CancellationToken cancellationToken) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.GetProfileAsync(gymId, actorId, revision, cancellationToken));

    [HttpPut]
    [AdministrativeQueryResponse]
    [EndpointSummary("Actualización del perfil del gimnasio seleccionado")]
    [EndpointDescription("Reemplaza los cuatro campos opcionales. Los valores omitidos, nulos o en blanco se eliminan. Requiere el encabezado X-CSRF-TOKEN.")]
    [ProducesResponseType<GymProfileSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public Task<ActionResult<GymProfileSettingsResponse>> Update([FromBody] GymProfileSettingsRequest request, CancellationToken cancellationToken) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.UpdateProfileAsync(gymId, actorId, revision, request, cancellationToken));

    [HttpGet("/api/gym/settings/student-payments")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar la inscripción y el descuento en efectivo")]
    [ProducesResponseType<StudentPaymentSettings>(StatusCodes.Status200OK)]
    public Task<ActionResult<StudentPaymentSettings>> GetStudentPayments(CancellationToken ct) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.GetStudentPaymentSettingsAsync(gymId, actorId, revision, ct));

    [HttpPut("/api/gym/settings/student-payments")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Configurar la inscripción y el descuento en efectivo")]
    [ProducesResponseType<StudentPaymentSettings>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ActionResult<StudentPaymentSettings>> UpdateStudentPayments([FromBody] StudentPaymentSettings settings, CancellationToken ct) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.UpdateStudentPaymentSettingsAsync(gymId, actorId, revision, settings, ct),
            "El importe de inscripción o el descuento en efectivo no es válido.");

    [HttpGet("/api/gym/settings/setup")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el progreso de la configuración inicial")]
    [ProducesResponseType<GymSetupResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<GymSetupResponse>> GetSetup(CancellationToken ct) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.ReadSetupAsync(gymId, actorId, revision, ct));

    [HttpPut("/api/gym/settings/setup")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Guardar el progreso de la configuración inicial")]
    [ProducesResponseType<GymSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ActionResult<GymSetupResponse>> SaveSetup([FromBody] GymSetupRequest request, CancellationToken ct) =>
        ExecuteAsync((gymId, actorId, revision) => gyms.SaveSetupAsync(gymId, actorId, revision, request, ct),
            "El paso de configuración no es válido.");

    private async Task<ActionResult<T>> ExecuteAsync<T>(Func<int, string, Guid, Task<T>> action,
        string invalidTitle = "Los datos del perfil del gimnasio no son válidos.")
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return Ok(await action(gymId.Value, actorId, revision));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: invalidTitle);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Gym settings operation failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "No se pudo procesar la configuración del gimnasio.");
        }
    }
}
