using System.Security.Claims;
using BLL.DTOs.Students;
using BLL.Exceptions;
using Entity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Static_X.API.Auth;

namespace Static_X.API.Controllers;

public sealed partial class StudentRoutinesController
{
    /// <summary>Generates a reviewable draft without publishing or changing student progress.</summary>
    [HttpPost("ai-suggestions")]
    [EnableRateLimiting("routine-ai-draft")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<RoutineAiSuggestionResponse>> GenerateSuggestion(int studentId, RoutineAiBriefRequest request,
        CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || string.IsNullOrWhiteSpace(actor) ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) || revision == Guid.Empty) return Forbid();
        try
        {
            var result = await suggestions.GenerateAsync(gym.Value, AccountRole.Trainer, actor, studentId, request, cancellationToken, revision);
            return result is null ? NotFound() : StatusCode(StatusCodes.Status201Created, result);
        }
        catch (RoutineAiDeclinedException)
        {
            return Problem(statusCode: 422, type: "urn:static-x:routine-ai-declined",
                title: "No se pudo crear un borrador válido. Revisá el pedido e intentá de nuevo.");
        }
        catch (RoutineAiUnavailableException)
        {
            return Problem(statusCode: 503, type: "urn:static-x:routine-ai-unavailable",
                title: "El generador no está disponible. Intentá de nuevo más tarde.");
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    /// <summary>Discards an open requester-owned suggestion without touching the published routine.</summary>
    [HttpPost("ai-suggestions/{suggestionId:guid}/discard")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DiscardSuggestion(int studentId, Guid suggestionId, CancellationToken cancellationToken)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!AccountScope.TryGetGymId(User, out var gym) || gym is null || string.IsNullOrWhiteSpace(actor) ||
            !Guid.TryParseExact(User.FindFirstValue("membership_revision"), "N", out var revision) || revision == Guid.Empty) return Forbid();
        try
        {
            var discarded = await suggestions.DiscardAsync(gym.Value, AccountRole.Trainer, actor, studentId, suggestionId,
                cancellationToken, revision);
            return discarded ? NoContent() : NotFound();
        }
        catch (RoutineAiSuggestionClosedException)
        {
            return Problem(statusCode: 409, type: "urn:static-x:routine-ai-suggestion-closed",
                title: "Este borrador ya fue aplicado o descartado. Generá uno nuevo.");
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }
}
