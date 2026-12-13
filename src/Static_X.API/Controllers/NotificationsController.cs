using System.Security.Claims;
using BLL.DTOs.Accounts;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize(Roles = nameof(AccountRole.GymAdmin))]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class NotificationsController : ControllerBase
{
    private readonly INotificationService notifications;

    public NotificationsController(INotificationService notifications)
    {
        this.notifications = notifications;
    }

    [HttpGet("preferences")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mis preferencias de notificaciones")]
    [ProducesResponseType<NotificationPreferencesResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReadPreferences(CancellationToken cancellationToken)
    {
        if (SelectedScope() is not { } scope) return Forbid();
        try { return Ok(await notifications.ReadPreferencesAsync(scope.Gym, scope.Actor, scope.Revision, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    [HttpPut("preferences")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Guardar mis preferencias de notificaciones")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SavePreferences([FromBody] NotificationPreferencesRequest request, CancellationToken cancellationToken)
    {
        if (SelectedScope() is not { } scope) return Forbid();
        try
        {
            await notifications.SavePreferencesAsync(scope.Gym, scope.Actor, scope.Revision, request, cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "Indique la preferencia para ambos tipos de aviso."); }
    }

    [HttpGet]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar mis notificaciones del gimnasio seleccionado")]
    [ProducesResponseType<NotificationPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List([FromQuery] NotificationListRequest request, CancellationToken cancellationToken)
    {
        if (SelectedScope() is not { } scope) return Forbid();
        try { return Ok(await notifications.ReadAsync(scope.Gym, scope.Actor, scope.Revision, request, cancellationToken)); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException exception) when (exception.ParamName == nameof(request))
        { return Problem(statusCode: 400, title: "El cursor de notificaciones no es válido."); }
    }

    [HttpPatch("{id:long}/read")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Marcar una notificación como leída")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> MarkRead(long id, CancellationToken cancellationToken) => UpdateReadAsync(id, cancellationToken);

    [HttpPatch("read-all")]
    [AdministrativeQueryResponse]
    [EndpointSummary("Marcar todas mis notificaciones como leídas")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IActionResult> MarkAllRead(CancellationToken cancellationToken) => UpdateReadAsync(null, cancellationToken);

    private async Task<IActionResult> UpdateReadAsync(long? id, CancellationToken cancellationToken)
    {
        if (SelectedScope() is not { } scope) return Forbid();
        if (id is <= 0) return Problem(statusCode: 400, title: "El identificador de notificación no es válido.");
        try
        {
            return await notifications.MarkReadAsync(scope.Gym, scope.Actor, scope.Revision, id, cancellationToken)
                ? NoContent() : Problem(statusCode: 404, title: "No se encontró la notificación.");
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }

    private (int Gym, string Actor, Guid Revision)? SelectedScope() =>
        AccountScope.TryGetGymId(User, out var gymId) && gymId is { } gym &&
        User.FindFirstValue(ClaimTypes.NameIdentifier) is { } actor &&
        Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision)
            ? (gym, actor, revision) : null;
}
