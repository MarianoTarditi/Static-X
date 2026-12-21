using System.Globalization;
using System.Security.Claims;
using Entity;

namespace Static_X.API.Auth;

internal static class AccountScope
{
    public static bool TryGetGymId(ClaimsPrincipal principal, out int? gymId)
    {
        gymId = null;
        var roles = principal.FindAll(ClaimTypes.Role).ToArray();
        var gyms = principal.FindAll("gym_id").ToArray();
        var revisions = principal.FindAll("membership_revision").ToArray();
        var versions = principal.FindAll("session_version").ToArray();
        var platform = principal.FindAll("platform_admin").ToArray();
        if (principal.FindAll(ClaimTypes.NameIdentifier).Count() != 1 || versions.Length != 1 || versions[0].Value != "person.v1" ||
            platform.Length != 1 || platform[0].Value is not ("true" or "false")) return false;
        var platformRoles = roles.Count(r => r.Value == nameof(AccountRole.SuperAdmin));
        if (platformRoles != (platform[0].Value == "true" ? 1 : 0)) return false;
        var tenant = roles.Where(r => r.Value != nameof(AccountRole.SuperAdmin)).ToArray();
        if (tenant.Length == 0) return gyms.Length == 0 && revisions.Length == 0;
        if (tenant.Length != 1 || !AccountRole.TryParse(tenant[0].Value, null, out var role) ||
            tenant[0].Value != role.ToString() || !(role == AccountRole.GymAdmin || role == AccountRole.Trainer || role == AccountRole.Student) || gyms.Length != 1 ||
            revisions.Length != 1 || !Guid.TryParseExact(revisions[0].Value, "N", out var revision) || revision == Guid.Empty ||
            !int.TryParse(gyms[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            return false;
        gymId = id;
        return true;
    }
}
