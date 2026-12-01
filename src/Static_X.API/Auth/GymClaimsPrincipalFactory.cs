using System.Security.Claims;
using DAL;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Static_X.API.Auth;

public sealed class GymClaimsPrincipalFactory(
    UserManager<IdentityAccount> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<IdentityAccount>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(IdentityAccount user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        // Persisted custom user claims are metadata, not a source of platform or tenant authority.
        foreach (var claim in identity.Claims.Where(c => c.Type == ClaimTypes.Role || c.Type is
                     "gym_id" or "membership_revision" or "session_version" or "platform_admin").ToArray())
            identity.RemoveClaim(claim);
        identity.AddClaim(new Claim("session_version", "person.v1"));
        identity.AddClaim(new Claim("platform_admin", user.IsPlatformAdministrator ? "true" : "false"));
        return identity;
    }
}
