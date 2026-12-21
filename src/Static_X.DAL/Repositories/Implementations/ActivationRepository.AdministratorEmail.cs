using DAL.Repositories.Exceptions;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Replaces the email of a pending initial gym administrator, assigning an existing administrator directly or queuing a fresh invitation.</summary>
public sealed partial class ActivationRepository
{
    /// <summary>Changes the unconfirmed initial administrator email under the gym lock, revoking prior links and assigning an existing administrator directly or queuing a new invitation.</summary>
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
        if (membership.IsAccepted) throw new InvitationAlreadyAcceptedException();
        // A fresh placeholder person belongs only to this provisioning; an existing client keeps its identity untouched.
        var placeholder = !user.EmailConfirmed && user.PasswordHash == null && !user.IsPlatformAdministrator &&
            !await context.GymMemberships.AnyAsync(m => m.AccountId == accountId && m.GymId != gymId, cancellationToken);
        if (!placeholder && !await IsExistingGymAdministratorAsync(user, cancellationToken)) throw new InvitationAlreadyAcceptedException();
        var normalized = users.NormalizeEmail(email);
        var target = user;
        if (normalized != user.NormalizedEmail)
        {
            var registered = await context.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
            if (registered is not null)
            {
                // Same rule as provisioning: only an existing client who already administers another gym is admitted.
                if (registered.IsPlatformAdministrator || !await IsExistingGymAdministratorAsync(registered, cancellationToken))
                    throw new EmailAlreadyRegisteredException();
                target = registered;
            }
            else if (placeholder)
            {
                user.Email = email;
                var update = await users.UpdateAsync(user);
                if (!update.Succeeded)
                {
                    if (update.Errors.Any(e => e.Code == "DuplicateEmail")) throw new EmailAlreadyRegisteredException();
                    throw new InvalidOperationException("Administrator email update failed.");
                }
            }
            else
            {
                var personId = Guid.NewGuid().ToString("N");
                target = new IdentityAccount { Id = personId, UserName = personId, Email = email, GymId = gymId, Role = AccountRole.GymAdmin };
                var creation = await users.CreateAsync(target);
                if (!creation.Succeeded)
                {
                    if (creation.Errors.Any(e => e.Code == "DuplicateEmail")) throw new EmailAlreadyRegisteredException();
                    throw new InvalidOperationException("Administrator account creation failed.");
                }
            }
        }
        await RevokePendingAsync(gymId, accountId, now, cancellationToken);
        // An existing administrator is admitted at once (approved product decision); only a never-activated person gets an invitation.
        var assignDirectly = target.EmailConfirmed && target.PasswordHash != null;
        if (target.Id != accountId) await ReassignPendingAdministratorAsync(gymId, accountId, placeholder, target.Id, assignDirectly, cancellationToken);
        else if (assignDirectly)
        {
            var seat = await context.GymMemberships.SingleAsync(m => m.AccountId == accountId && m.GymId == gymId && m.Role == AccountRole.GymAdmin, cancellationToken);
            seat.IsAccepted = true;
            seat.IsEnabled = true;
            seat.Revision = Guid.NewGuid();
        }
        if (!assignDirectly)
        {
            context.ActivationInvitations.Add(new ActivationInvitation
            {
                Id = invitationId,
                GymId = gymId,
                AccountId = target.Id,
                ExpectedRole = AccountRole.GymAdmin,
                TokenHash = tokenHash,
                ExpiresAt = expiresAt.UtcDateTime
            });
            context.ActivationOutbox.Add(new ActivationOutbox
            { Id = Guid.NewGuid(), InvitationId = invitationId, ProtectedToken = protectedToken, CreatedAt = now.UtcDateTime, NextAttemptAt = now.UtcDateTime });
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Moves the pending GymAdmin seat to another person (accepted at once for an existing administrator) and deletes a never-activated placeholder that no longer belongs anywhere.</summary>
    private async Task ReassignPendingAdministratorAsync(int gymId, string previousId, bool deletePrevious, string targetId, bool accepted,
        CancellationToken cancellationToken)
    {
        // Tracked removals keep the change tracker consistent with the deleted rows before the placeholder itself is removed.
        context.GymMemberships.RemoveRange(await context.GymMemberships.Where(m => m.AccountId == previousId && m.GymId == gymId &&
            m.Role == AccountRole.GymAdmin && !m.IsAccepted).ToListAsync(cancellationToken));
        var record = await context.ProvisioningRequests.SingleAsync(r => r.GymId == gymId && r.InitialAdminAccountId == previousId, cancellationToken);
        record.InitialAdminAccountId = targetId;
        if (deletePrevious)
        {
            var invitationIds = await context.ActivationInvitations.Where(i => i.AccountId == previousId).Select(i => i.Id).ToListAsync(cancellationToken);
            context.ActivationOutbox.RemoveRange(await context.ActivationOutbox.Where(o => invitationIds.Contains(o.InvitationId)).ToListAsync(cancellationToken));
            context.ActivationInvitations.RemoveRange(await context.ActivationInvitations.Where(i => i.AccountId == previousId).ToListAsync(cancellationToken));
        }
        await context.SaveChangesAsync(cancellationToken);
        context.GymMemberships.Add(new GymMembership { AccountId = targetId, GymId = gymId, Role = AccountRole.GymAdmin, IsAccepted = accepted, IsEnabled = accepted });
        if (!deletePrevious) return;
        var previous = await context.Users.SingleAsync(u => u.Id == previousId, cancellationToken);
        var deletion = await users.DeleteAsync(previous);
        if (!deletion.Succeeded) throw new InvalidOperationException("Placeholder administrator removal failed.");
    }
}
