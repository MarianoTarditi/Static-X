using System.Globalization;
using System.Security.Claims;
using BLL.Services.Interfaces;
using Entity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Static_X.API.Auth;

/// <summary>A module and action that the selected membership must hold.</summary>
public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public PermissionModule Module { get; }
    public PermissionAction Action { get; }

    public PermissionRequirement(PermissionModule module, PermissionAction action)
    {
        Module = module;
        Action = action;
    }
}

/// <summary>Builds permission policies on demand from their names and defers every other policy to the default provider.</summary>
public sealed class PermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider fallback;

    public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        this.fallback = new DefaultAuthorizationPolicyProvider(options);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => fallback.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(RequirePermissionAttribute.PolicyPrefix, StringComparison.Ordinal)) return fallback.GetPolicyAsync(policyName);
        var parts = policyName[RequirePermissionAttribute.PolicyPrefix.Length..].Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var module) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var action) ||
            !PermissionModule.TryFromValue(module, out var moduleValue) || !PermissionAction.TryFromValue(action, out var actionValue))
            return Task.FromResult<AuthorizationPolicy?>(null);
        return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(moduleValue, actionValue))
            .Build());
    }
}

/// <summary>Resolves the selected membership's effective permissions through the business service; administrators always pass.</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly IAccessControlService accessControl;
    private readonly IHttpContextAccessor http;

    public PermissionAuthorizationHandler(IAccessControlService accessControl, IHttpContextAccessor http)
    {
        this.accessControl = accessControl;
        this.http = http;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var principal = context.User;
        var accountId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (accountId is null || !AccountScope.TryGetGymId(principal, out var gymId) || gymId is not int gym) return;
        var roleName = principal.FindAll(ClaimTypes.Role).Select(r => r.Value).FirstOrDefault(r => r != nameof(AccountRole.SuperAdmin));
        if (!AccountRole.TryFromName(roleName, out var role)) return;
        var cancellation = http.HttpContext?.RequestAborted ?? CancellationToken.None;
        if (await accessControl.HasPermissionAsync(gym, role, accountId, requirement.Module, requirement.Action, cancellation))
            context.Succeed(requirement);
    }
}
