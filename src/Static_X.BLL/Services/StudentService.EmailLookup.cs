using BLL.DTOs.Students;
using Entity;

namespace BLL;

/// <summary>Finds a ficha by exact normalized email within the selected gym and staff scope.</summary>
public sealed partial class StudentService
{
    /// <summary>Validates the email and returns the matching same-gym ficha visible to the staff member, or null.</summary>
    public async Task<StudentEmailLookupResponse?> FindByEmailAsync(int gymId, AccountRole role, string? email,
        CancellationToken cancellationToken = default, string? trainerId = null, Guid? revision = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (!(role == AccountRole.GymAdmin || role == AccountRole.Trainer))
            throw new ArgumentException("The email lookup requires a tenant staff role.", nameof(role));
        var normalized = NormalizeEmail(email?.Trim() ?? string.Empty);
        var now = time.GetUtcNow();
        var today = GetBusinessDate(now);
        var row = await repository.FindRosterRowByEmailAsync(gymId, normalized, now.UtcDateTime, today, today.AddDays(9), cancellationToken,
            ResolveTrainerScope(trainerId, revision, role == AccountRole.Trainer));
        return row is null ? null : new StudentEmailLookupResponse(row.Id, row.FirstName, row.LastName, row.IsActive, row.AppAccessState);
    }
}
