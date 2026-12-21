using Entity;
using Microsoft.AspNetCore.Identity;

namespace DAL;

// Identity adapter deliberately owned by the Entity assembly; Account is the pure domain model.
public sealed class IdentityAccount : IdentityUser
{
    // Person name captured when an invitation creates the person; empty for legacy rows.
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public bool IsPlatformAdministrator { get; set; }
    // Historical metadata only. Tenant authority comes exclusively from explicit memberships.
    public int? GymId { get; set; }
    // Defaults to the least-privileged catalog value because catalog classes cannot hold an undefined zero.
    public AccountRole Role { get; set; } = AccountRole.Student;
    public bool IsEnabled { get; set; } = true;
    public bool StudentAccessSuspended { get; set; }
}
