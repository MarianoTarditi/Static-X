using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Logically deletes suspended gyms while keeping every stored fact.</summary>
public sealed partial class GymRepository
{
    /// <summary>Marks a suspended live gym as deleted under the gym mutex and rotates its membership revisions.</summary>
    public async Task<GymDeletionOutcome> DeleteAsync(int gymId, string actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await RequirePlatformAsync(actorId, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return GymDeletionOutcome.NotFound;
        var gym = await context.Gimnasios.SingleOrDefaultAsync(g => g.Id == gymId && g.DeletedAt == null, cancellationToken);
        if (gym is null) return GymDeletionOutcome.NotFound;
        if (gym.IsEnabled || !await context.Set<GymSubscription>().AnyAsync(s => s.GymId == gymId && s.SuspendedAtUtc != null, cancellationToken))
            return GymDeletionOutcome.NotSuspended;
        gym.DeletedAt = now;
        foreach (var membership in await context.GymMemberships.Where(m => m.GymId == gymId).ToArrayAsync(cancellationToken))
            membership.Revision = Guid.NewGuid();
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return GymDeletionOutcome.Deleted;
    }
}
