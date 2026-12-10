using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Preserves access to historical day pass receipts for authorized staff.</summary>
public sealed partial class ReceptionRepository
{
    /// <summary>Returns the disabled price after checking live staff authority.</summary>
    public async Task<long> GetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken ct)
    {
        await RequireDayPassStaffAsync(gymId, role, actorId, revision, ct);
        return 0;
    }

    /// <summary>Reads the historical receipt within the selected gym.</summary>
    public async Task<ReceptionDayPass?> ReadDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, long id, CancellationToken ct)
    {
        await RequireDayPassStaffAsync(gymId, role, actorId, revision, ct);
        return await context.Set<ReceptionDayPass>().AsNoTracking().SingleOrDefaultAsync(row => row.GymId == gymId && row.Id == id, ct);
    }

    /// <summary>Requires a live selected staff membership in an enabled gym.</summary>
    private async Task RequireDayPassStaffAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken ct)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer) ||
            !await HasLiveMembershipAsync(gymId, role, actorId, revision, ct) ||
            !await context.Gimnasios.AnyAsync(gym => gym.Id == gymId && gym.IsEnabled, ct)) throw new UnauthorizedAccessException();
    }
}
