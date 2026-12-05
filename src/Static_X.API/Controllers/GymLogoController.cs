using System.Security.Claims;
using BLL.DTOs.Gyms;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/gym/settings/profile/logo")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
[GymLogoResponseHeaders]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class GymLogoController : ControllerBase
{
    private readonly IGymService gyms;
    private readonly ILogger<GymLogoController> logger;

    public GymLogoController(IGymService gyms, ILogger<GymLogoController> logger)
    {
        this.gyms = gyms;
        this.logger = logger;
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consulta del logo privado del gimnasio seleccionado")]
    [EndpointDescription("Devuelve los bytes del logo con el tipo de imagen detectado por el servidor.")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(CancellationToken cancellationToken) =>
        ExecuteAsync(async (gymId, actorId, revision) =>
        {
            var logo = await gyms.GetLogoAsync(gymId, actorId, revision, cancellationToken);
            return logo is null
                ? Problem(statusCode: 404, title: "El gimnasio no tiene un logo configurado.")
                : File(logo.Content, logo.MediaType);
        });

    [HttpPut]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(GymLogoUpload.MaxBytes + 1L)]
    [RequireGymLogoCsrfHeader]
    [EndpointSummary("Carga o reemplazo del logo privado del gimnasio seleccionado")]
    [EndpointDescription("Envíe los bytes de una imagen PNG, JPEG o WebP, sin formulario, de hasta 1 MiB y 1024 × 1024 píxeles. Requiere el encabezado X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public Task<IActionResult> Put(CancellationToken cancellationToken) =>
        ExecuteAsync(async (gymId, actorId, revision) =>
        {
            if (Request.ContentLength > GymLogoUpload.MaxBytes) return TooLarge();
            using var payload = new MemoryStream();
            var buffer = new byte[8192];
            while (payload.Length <= GymLogoUpload.MaxBytes)
            {
                var remaining = GymLogoUpload.MaxBytes + 1 - (int)payload.Length;
                var read = await Request.Body.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)), cancellationToken);
                if (read == 0) break;
                if (read == remaining) return TooLarge();
                payload.Write(buffer, 0, read);
            }

            await gyms.ReplaceLogoAsync(gymId, actorId, revision, new GymLogoUpload(payload.ToArray()), cancellationToken);
            return NoContent();
        });

    [HttpDelete]
    [AdministrativeQueryResponse]
    [RequireGymLogoCsrfHeader]
    [EndpointSummary("Eliminación del logo privado del gimnasio seleccionado")]
    [EndpointDescription("Quita el logo si está configurado. Requiere el encabezado X-CSRF-TOKEN.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Delete(CancellationToken cancellationToken) =>
        ExecuteAsync(async (gymId, actorId, revision) =>
        {
            await gyms.DeleteLogoAsync(gymId, actorId, revision, cancellationToken);
            return NoContent();
        });

    private async Task<IActionResult> ExecuteAsync(Func<int, string, Guid, Task<IActionResult>> action)
    {
        if (!AccountScope.TryGetGymId(User, out var gymId) || gymId is null ||
            User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } actorId ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision))
            return Forbid();

        try
        {
            return await action(gymId.Value, actorId, revision);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == 413)
        {
            return TooLarge();
        }
        catch (BadHttpRequestException)
        {
            return Problem(statusCode: 400, title: "La solicitud no es válida.");
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: "El logo debe ser una imagen PNG, JPEG o WebP válida de hasta 1024 × 1024 píxeles.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError("Gym logo operation failed. Trace identifier: {TraceIdentifier}", HttpContext.TraceIdentifier);
            return Problem(statusCode: 500, title: "No se pudo procesar el logo del gimnasio.");
        }
    }

    private ObjectResult TooLarge() => Problem(statusCode: 413, title: "El logo no puede superar 1 MiB.");
}

[AttributeUsage(AttributeTargets.Class)]
internal sealed class GymLogoResponseHeadersAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class RequireGymLogoCsrfHeaderAttribute : Attribute, IAuthorizationFilter, IOrderedFilter
{
    // Before MVC antiforgery (1000): do not let missing headers trigger multipart/form parsing.
    public int Order => 950;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (string.IsNullOrWhiteSpace(context.HttpContext.Request.Headers["X-CSRF-TOKEN"]))
            context.Result = new BadRequestObjectResult(new ProblemDetails { Status = 400, Title = "La solicitud no es válida." });
        // MVC's existing filter still validates the header against the antiforgery cookie.
    }
}
