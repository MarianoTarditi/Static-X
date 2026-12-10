using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists the setup cursor for the selected enabled gym.</summary>
public sealed partial class GymRepository
{
    /// <summary>Distinguishes unsaved progress from a request without live administrator authority.</summary>
    public async Task<GymSetupProgress?> ReadSetupProgressAsync(int gymId, string actorId, Guid revision, CancellationToken ct)
    {
        var result = await (from gym in SelectedProfile(gymId, actorId, revision)
                            join progress in context.Set<GymSetupProgress>() on gym.Id equals progress.GymId into rows
                            from progress in rows.DefaultIfEmpty()
                            select new { Progress = progress }).AsNoTracking().SingleOrDefaultAsync(ct)
            ?? throw new UnauthorizedAccessException();
        return result.Progress;
    }

    /// <summary>Serializes saves with gym enablement and preserves a completed wizard on later writes.</summary>
    public async Task<GymSetupProgress> SaveSetupProgressAsync(int gymId, string actorId, Guid revision, string step,
        DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1 ||
            !await SelectedProfile(gymId, actorId, revision).AnyAsync(ct)) throw new UnauthorizedAccessException();

        var rows = context.Set<GymSetupProgress>();
        var progress = await rows.SingleOrDefaultAsync(row => row.GymId == gymId, ct);
        if (progress is null)
        {
            progress = new GymSetupProgress { GymId = gymId, Step = step, UpdatedAt = now };
            rows.Add(progress);
        }
        else if (progress.Step != step && progress.Step != "Completed")
        {
            progress.Step = step;
            progress.UpdatedAt = now;
        }

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return progress;
    }
}
