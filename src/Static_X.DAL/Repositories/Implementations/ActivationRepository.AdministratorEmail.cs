using DAL.Repositories.Exceptions;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Replaces the email of a pending initial gym administrator and queues a fresh invitation.</summary>
public sealed partial class ActivationRepository
{
    /// <summary>Changes the unconfirmed initial administrator email under the gym lock, revoking prior links and queuing a new invitation.</summary>
    public async Task<bool> ChangeAdministratorEmailAsync(int gymId, string accountId, string email, string tokenHash, Guid invitationId,
        string protectedToken, DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        if (!await context.Gimnasios.AnyAsync(g => g.Id == gymId && g.DeletedAt == null, cancellationToken) ||
            !await context.ProvisioningRequests.AnyAsync(r => r.GymId == gymId && r.InitialAdminAccountId == accountId, cancellationToken))
            return false;
        var membership = await context.GymMemberships.AsNoTracking().SingleOrDefaultAsync(m => m.AccountId == accountId && m.GymId == gymId &&
            m.Role == AccountRole.GymAdmin, cancellationToken);
        var user = await context.Users.SingleOrDefaultAsync(u => u.Id == accountId, cancellationToken);
        if (membership is null || user is null) return false;
        if (membership.IsAccepted || user.EmailConfirmed || user.PasswordHash != null) throw new InvitationAlreadyAcceptedException();
        // The pending person must belong only to this provisioning so the change cannot rename anyone else's identity.
        if (await context.GymMemberships.AnyAsync(m => m.AccountId == accountId && m.GymId != gymId, cancellationToken) ||
            user.IsPlatformAdministrator) throw new InvitationAlreadyAcceptedException();
        var normalized = users.NormalizeEmail(email);
        if (normalized != user.NormalizedEmail &&
            await context.Users.AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken)) throw new EmailAlreadyRegisteredException();
        user.Email = email;
        var update = await users.UpdateAsync(user);
        if (!update.Succeeded)
        {
            if (update.Errors.Any(e => e.Code == "DuplicateEmail")) throw new EmailAlreadyRegisteredException();
            throw new InvalidOperationException("Administrator email update failed.");
        }
        await RevokePendingAsync(gymId, accountId, now, cancellationToken);
        context.ActivationInvitations.Add(new ActivationInvitation
        {
            Id = invitationId,
            GymId = gymId,
            AccountId = accountId,
            ExpectedRole = AccountRole.GymAdmin,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt.UtcDateTime,
            RequiresOwnershipAcceptance = false
        });
        context.ActivationOutbox.Add(new ActivationOutbox
        { Id = Guid.NewGuid(), InvitationId = invitationId, ProtectedToken = protectedToken, CreatedAt = now.UtcDateTime, NextAttemptAt = now.UtcDateTime });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
