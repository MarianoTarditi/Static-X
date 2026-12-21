using DAL.Repositories.Exceptions;
using Entity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Creates additional gyms owned by an authenticated person who already administers a gym.</summary>
public sealed partial class ActivationRepository
{
    /// <summary>Maximum self-created gyms a person may hold while they still await first enablement.</summary>
    private const int MaxPendingOwnGyms = 3;

    /// <summary>Creates a disabled gym with an accepted GymAdmin membership for the stamp-validated person, or replays a prior request with the same key.</summary>
    public async Task<int?> CreateOwnGymAsync(string accountId, string securityStamp, string key, string gymName, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var existing = await context.ProvisioningRequests.AsNoTracking().SingleOrDefaultAsync(r => r.IdempotencyKey == key, cancellationToken);
        if (existing is not null) return await VerifyOwnGymAsync(existing, accountId, gymName, cancellationToken);
        var person = await context.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == accountId && u.SecurityStamp == securityStamp, cancellationToken);
        if (person is null || !string.Equals(person.SecurityStamp, securityStamp, StringComparison.Ordinal)) return null;
        if (person.IsPlatformAdministrator) throw new PlatformAccountMembershipException();
        if (!await IsLiveGymAdministratorAsync(person, cancellationToken)) throw new UnauthorizedAccessException();
        var pending = await context.ProvisioningRequests.CountAsync(r => r.InitialAdminAccountId == accountId &&
            context.Gimnasios.Any(g => g.Id == r.GymId && g.DeletedAt == null && !g.IsEnabled) &&
            context.Set<GymSubscription>().Any(s => s.GymId == r.GymId && s.StartedAtUtc == null), cancellationToken);
        if (pending >= MaxPendingOwnGyms) throw new PendingGymLimitException();
        var gym = new Gym { Name = gymName, IsEnabled = false };
        context.Gimnasios.Add(gym);
        await context.SaveChangesAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gym.Id, cancellationToken) != 1)
            throw new InvalidOperationException("The target gym is unavailable.");
        // The actor is already authenticated as this person, so ownership is admitted directly without an invitation.
        context.GymMemberships.Add(new GymMembership { AccountId = accountId, GymId = gym.Id, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
        context.ProvisioningRequests.Add(new GymProvisioningRecord { IdempotencyKey = key, GymId = gym.Id, InitialAdminAccountId = accountId });
        context.Add(new GymSubscription { GymId = gym.Id });
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(cancellationToken);
            var winner = await context.ProvisioningRequests.AsNoTracking().SingleOrDefaultAsync(r => r.IdempotencyKey == key, cancellationToken);
            if (winner is null) throw;
            return await VerifyOwnGymAsync(winner, accountId, gymName, cancellationToken);
        }
        return gym.Id;
    }

    /// <summary>Tells whether a confirmed non-platform person holds a live accepted, enabled and unblocked GymAdmin membership in a non-deleted gym.</summary>
    private async Task<bool> IsLiveGymAdministratorAsync(IdentityAccount person, CancellationToken cancellationToken) =>
        !person.IsPlatformAdministrator && person.IsEnabled && person.EmailConfirmed && person.PasswordHash != null &&
        await context.GymMemberships.AnyAsync(m => m.AccountId == person.Id && m.Role == AccountRole.GymAdmin && m.IsAccepted && m.IsEnabled &&
            !m.IsBlocked && context.Gimnasios.Any(g => g.Id == m.GymId && g.DeletedAt == null), cancellationToken);

    /// <summary>Checks that a replayed self-creation key belongs to the same person and gym name.</summary>
    private async Task<int> VerifyOwnGymAsync(GymProvisioningRecord existing, string accountId, string gymName, CancellationToken cancellationToken)
    {
        if (existing.InitialAdminAccountId != accountId ||
            await context.Gimnasios.Where(g => g.Id == existing.GymId).Select(g => g.Name).SingleAsync(cancellationToken) != gymName)
            throw new ProvisioningConflictException();
        return existing.GymId;
    }
}
