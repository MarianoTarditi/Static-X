using System.Security.Claims;
using BLL.DTOs.Reception;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/student/me/reception")]
[Authorize(Roles = nameof(AccountRole.Student))]
public sealed class StudentReceptionController : ControllerBase
{
    private readonly IReceptionService reception;

    public StudentReceptionController(IReceptionService reception)
    {
        this.reception = reception;
    }

    [HttpPost("pass")]
    [AllowWithoutPayment]
    [EndpointSummary("Emisión de un pase de ingreso")]
    [EndpointDescription("Emite un pase de 30 segundos para la ficha propia activa con cuota mensual vigente. Requiere X-CSRF-TOKEN.")]
    [ProducesResponseType<ReceptionPassResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ReceptionPassResponse>> Issue(CancellationToken cancellationToken)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            var pass = await reception.IssuePassAsync(gymId.Value, AccountRole.Student, actorId, revision, cancellationToken);
            return pass is null ? Problem(statusCode: 403, title: "Se requiere una ficha activa con cobertura de pagos vigente.") : Ok(pass);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }
}
