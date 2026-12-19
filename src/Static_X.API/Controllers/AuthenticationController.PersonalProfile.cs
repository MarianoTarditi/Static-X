using System.Security.Claims;
using BLL.DTOs.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Static_X.API.Auth;
using Static_X.API.Filters;

namespace Static_X.API.Controllers;

public sealed partial class AuthenticationController
{
    [HttpGet("profile")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [EndpointSummary("Consultar el nombre visible de la cuenta personal")]
    [ProducesResponseType<PersonalProfileResponse>(StatusCodes.Status200OK)]
    public Task<ActionResult<PersonalProfileResponse>> ReadPersonalProfile(CancellationToken ct) =>
        ExecutePersonalProfileAsync((id, stamp) => accounts.ReadPersonalProfileAsync(id, stamp, ct));

    [HttpPut("profile")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Actualizar el nombre visible de la cuenta personal")]
    [ProducesResponseType<PersonalProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ActionResult<PersonalProfileResponse>> UpdatePersonalProfile([FromBody] PersonalProfileRequest request, CancellationToken ct) =>
        ExecutePersonalProfileAsync((id, stamp) => accounts.UpdatePersonalProfileAsync(id, stamp, request, ct));


    [HttpPut("profile/name")]
    [Authorize]
    [AllowWithoutPayment]
    [AdministrativeQueryResponse]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Actualizar el nombre y apellido de la cuenta personal")]
    [ProducesResponseType<PersonNameResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PersonNameResponse>> UpdatePersonalName([FromBody] PersonNameRequest request, CancellationToken ct)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } id ||
            User.FindFirstValue("AspNet.Identity.SecurityStamp") is not { } stamp) return Forbid();
        try
        {
            var name = await accounts.UpdatePersonalNameAsync(id, stamp, request, ct);
            return name is null ? Forbid() : Ok(name);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Ingresá nombre y apellido válidos de hasta 100 caracteres."); }
    }
    private async Task<ActionResult<PersonalProfileResponse>> ExecutePersonalProfileAsync(Func<string, string, Task<PersonalProfileResponse?>> action)
    {
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) is not { } id ||
            User.FindFirstValue("AspNet.Identity.SecurityStamp") is not { } stamp) return Forbid();
        try
        {
            var profile = await action(id, stamp);
            return profile is null ? Forbid() : Ok(profile);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Ingrese un nombre visible válido de hasta 100 caracteres."); }
    }
}
