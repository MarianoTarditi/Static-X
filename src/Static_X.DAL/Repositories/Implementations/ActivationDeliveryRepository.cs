using DAL.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Entity;

namespace DAL.Repositories.Implementation;

/// <summary>Manages temporary leases, eligibility and retries for pending activation deliveries.</summary>
public sealed class ActivationDeliveryRepository : IActivationDeliveryRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the context that stores invitations and delivery leases.</summary>
    public ActivationDeliveryRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Selects invitations with current role and scope while requiring an active link for Student accounts.</summary>
    private IQueryable<ActivationInvitation> EligibleInvitations(DateTime utc) => context.ActivationInvitations.Where(i =>
        i.ExpiresAt > utc && i.RevokedAt == null && i.ConsumedAt == null &&
        context.Gimnasios.Any(g => g.Id == i.GymId && (g.IsEnabled || i.ExpectedRole == AccountRole.GymAdmin &&
            context.Set<GymSubscription>().Any(s => s.GymId == g.Id && s.StartedAtUtc == null) &&
            context.ProvisioningRequests.Any(r => r.GymId == g.Id && r.InitialAdminAccountId == i.AccountId))) &&
        context.GymMemberships.Any(m => m.AccountId == i.AccountId && m.GymId == i.GymId && m.Role == i.ExpectedRole &&
            !m.IsAccepted && !m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended) &&
        context.Users.Any(u => u.Id == i.AccountId && u.IsEnabled &&
            (i.RequiresOwnershipAcceptance ? u.EmailConfirmed && u.PasswordHash != null : !u.EmailConfirmed && u.PasswordHash == null) &&
            (i.ExpectedRole == AccountRole.GymAdmin ||
                context.TenantInvitationRequests.Any(r => r.GymId == i.GymId && r.AccountId == u.Id &&
                    r.Role == i.ExpectedRole && r.NormalizedEmail == u.NormalizedEmail &&
                    (r.Role == AccountRole.Trainer || r.Role == AccountRole.Student &&
                        context.Alumnos.Any(s => s.Id == r.StudentId && s.GymId == i.GymId && s.IsActive &&
                            (i.RequiresOwnershipAcceptance ? s.AccountId == null : s.AccountId == u.Id)))))));

    /// <summary>Discards tokens from finished invitations and attempts a five-minute lease on a pending eligible delivery.</summary>
    public async Task<ActivationDelivery?> LeaseDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        // Discard secrets for terminal jobs even if no future dispatch can claim them.
        await context.ActivationOutbox.Where(o => o.ProtectedToken != string.Empty &&
            context.ActivationInvitations.Any(i => i.Id == o.InvitationId &&
                (i.ExpiresAt <= utc || i.RevokedAt != null || i.ConsumedAt != null)))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ProtectedToken, string.Empty)
                .SetProperty(o => o.NextAttemptAt, (DateTime?)null), cancellationToken);

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var candidate = await (from o in context.ActivationOutbox.AsNoTracking()
                                   join i in EligibleInvitations(utc).AsNoTracking() on o.InvitationId equals i.Id
                                   join u in context.Users.AsNoTracking() on i.AccountId equals u.Id
                                   where o.SentAt == null && o.ProtectedToken != string.Empty && o.NextAttemptAt <= utc &&
                                       (o.LeaseExpiresAt == null || o.LeaseExpiresAt <= utc) &&
                                       i.ExpiresAt > utc && i.RevokedAt == null && i.ConsumedAt == null &&
                                       u.IsEnabled
                                   orderby o.NextAttemptAt, o.Id
                                   select new { o.Id, o.InvitationId }).FirstOrDefaultAsync(cancellationToken);
            if (candidate is null) return null;
            var owner = Guid.NewGuid();
            var claimed = await context.ActivationOutbox.Where(o => o.Id == candidate.Id &&
                    o.SentAt == null && o.ProtectedToken != string.Empty && o.NextAttemptAt <= utc &&
                    (o.LeaseExpiresAt == null || o.LeaseExpiresAt <= utc) &&
                    EligibleInvitations(utc).Any(i => i.Id == o.InvitationId))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.LeaseOwner, owner)
                    .SetProperty(o => o.LeaseExpiresAt, utc.AddMinutes(5)), cancellationToken);
            if (claimed != 1) continue;
            var leased = await (from o in context.ActivationOutbox.AsNoTracking()
                                join i in EligibleInvitations(utc).AsNoTracking() on o.InvitationId equals i.Id
                                join u in context.Users.AsNoTracking() on i.AccountId equals u.Id
                                where o.Id == candidate.Id && o.LeaseOwner == owner
                                select new
                                {
                                    o.Id, InvitationId = i.Id, u.Email, o.ProtectedToken, u.FirstName, u.LastName,
                                    // A Student invitation greets the explicitly selected ficha holder from the persisted request snapshot.
                                    Student = (from r in context.TenantInvitationRequests
                                               join s in context.Alumnos on r.StudentId equals s.Id
                                               where i.ExpectedRole == AccountRole.Student && r.GymId == i.GymId && r.AccountId == u.Id &&
                                                   r.Role == AccountRole.Student && s.GymId == i.GymId
                                               orderby r.Key
                                               select s.FirstName + " " + s.LastName).FirstOrDefault(),
                                    Gym = context.Gimnasios.Where(g => g.Id == i.GymId)
                                        .Select(g => g.DisplayName ?? g.Name).FirstOrDefault()
                                }).SingleOrDefaultAsync(cancellationToken);
            if (leased is null) return null;
            var recipient = string.IsNullOrWhiteSpace(leased.Student) ? leased.FirstName + " " + leased.LastName : leased.Student;
            return new ActivationDelivery(leased.Id, leased.InvitationId, owner, leased.Email!, leased.ProtectedToken,
                recipient, leased.Gym);
        }
        return null;
    }

    /// <summary>Checks that the lease is current and the associated invitation and account still permit delivery.</summary>
    public Task<bool> IsCurrentAsync(ActivationDelivery delivery, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.ActivationOutbox.AsNoTracking().AnyAsync(o => o.Id == delivery.OutboxEntryId &&
            o.LeaseOwner == delivery.LeaseId && o.LeaseExpiresAt > now.UtcDateTime &&
            o.SentAt == null && o.ProtectedToken != string.Empty &&
            EligibleInvitations(now.UtcDateTime).Any(i => i.Id == o.InvitationId), cancellationToken);

    /// <summary>Records provider acceptance or schedules a retry if the invitation remains eligible and releases the attempt's lease.</summary>
    public async Task CompleteAsync(ActivationDelivery delivery, DateTimeOffset now, bool accepted,
        CancellationToken cancellationToken)
    {
        var utc = now.UtcDateTime;
        // An unknown provider outcome is retried with the same provider idempotency key.
        var count = await context.ActivationOutbox.AsNoTracking()
            .Where(o => o.Id == delivery.OutboxEntryId && o.LeaseOwner == delivery.LeaseId)
            .Select(o => o.AttemptCount).SingleOrDefaultAsync(cancellationToken);
        var delay = TimeSpan.FromMinutes(Math.Min(60, Math.Pow(2, Math.Min(count, 6))));
        await context.ActivationOutbox.Where(o => o.Id == delivery.OutboxEntryId &&
                o.LeaseOwner == delivery.LeaseId && o.SentAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.AttemptCount, o => o.AttemptCount + 1)
                .SetProperty(o => o.SentAt, accepted ? utc : (DateTime?)null)
                .SetProperty(o => o.ProtectedToken, o => !accepted && o.ProtectedToken != string.Empty &&
                    context.ActivationInvitations.Any(i => i.Id == o.InvitationId &&
                        i.ExpiresAt > utc && i.RevokedAt == null && i.ConsumedAt == null)
                    ? o.ProtectedToken : string.Empty)
                .SetProperty(o => o.NextAttemptAt, o => !accepted && o.ProtectedToken != string.Empty &&
                    context.ActivationInvitations.Any(i => i.Id == o.InvitationId &&
                        i.ExpiresAt > utc && i.RevokedAt == null && i.ConsumedAt == null)
                    ? utc.Add(delay) : (DateTime?)null)
                .SetProperty(o => o.LeaseOwner, (Guid?)null)
                .SetProperty(o => o.LeaseExpiresAt, (DateTime?)null), cancellationToken);
    }
}
