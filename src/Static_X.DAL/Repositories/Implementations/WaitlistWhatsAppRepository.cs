using System.Data;
using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Serializes per-gym consent writes and sender proof against fresh membership and ficha facts.</summary>
public sealed class WaitlistWhatsAppRepository : IWaitlistWhatsAppRepository
{
    private readonly StaticXDbContext context;
    private readonly TimeProvider clock;

    /// <summary>Receives scoped storage and the deterministic expiration clock.</summary>
    public WaitlistWhatsAppRepository(StaticXDbContext context, TimeProvider clock)
    {
        this.context = context;
        this.clock = clock;
    }

    /// <summary>Reads only the current live selected Student's explicitly bound consent without contact data.</summary>
    public async Task<WaitlistWhatsAppConsent?> ReadAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var studentId = await LockOwnAsync(gymId, actorId, revision, cancellationToken);
        var consent = await LoadOwnAsync(gymId, actorId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return consent?.StudentId == studentId && consent.MembershipRevision == revision ? consent : null;
    }

    /// <summary>Replaces any earlier authorization and outstanding code only after current own authority is checked.</summary>
    public async Task<WaitlistWhatsAppConsent> StartAsync(int gymId, string actorId, Guid revision, string senderDigest,
        string challengeDigest, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var studentId = await LockOwnAsync(gymId, actorId, revision, cancellationToken);
        var consent = await LoadOwnAsync(gymId, actorId, cancellationToken);
        if (consent is null)
        {
            consent = new WaitlistWhatsAppConsent { GymId = gymId, AccountId = actorId };
            context.WaitlistWhatsAppConsents.Add(consent);
        }
        consent.StudentId = studentId;
        consent.MembershipRevision = revision;
        consent.SenderDigest = senderDigest;
        consent.ChallengeDigest = challengeDigest;
        consent.ExpiresAt = clock.GetUtcNow().ToUniversalTime().Add(lifetime);
        consent.VerifiedAt = null;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return consent;
    }

    /// <summary>Removes the caller's pending or verified authorization without requiring payment coverage.</summary>
    public async Task RevokeAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockOwnAsync(gymId, actorId, revision, cancellationToken);
        var consent = await LoadOwnAsync(gymId, actorId, cancellationToken);
        if (consent is not null)
        {
            context.WaitlistWhatsAppConsents.Remove(consent);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Consumes a strict-deadline code only for an independently trusted recipient gym and matching authenticated sender.</summary>
    public async Task<bool> VerifyAsync(int recipientGymId, string authenticatedSenderDigest, string challengeDigest,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, recipientGymId, cancellationToken) != 1) return false;
        var consent = await context.WaitlistWhatsAppConsents.SingleOrDefaultAsync(c => c.GymId == recipientGymId &&
            c.ChallengeDigest == challengeDigest, cancellationToken);
        if (consent is null) return false;
        await context.Entry(consent).ReloadAsync(cancellationToken);
        var now = clock.GetUtcNow().ToUniversalTime();
        if (context.Entry(consent).State == EntityState.Detached || consent.ChallengeDigest != challengeDigest || consent.SenderDigest != authenticatedSenderDigest ||
            consent.ExpiresAt is not { } expiry || now >= expiry ||
            !await OwnStudents(recipientGymId, consent.AccountId, consent.MembershipRevision)
                .AnyAsync(s => s.Id == consent.StudentId, cancellationToken)) return false;
        consent.ChallengeDigest = null;
        consent.ExpiresAt = null;
        consent.VerifiedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Acquires the shared gym mutex before checking selected Student revision and explicit active ficha linkage.</summary>
    private async Task<int> LockOwnAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) throw new UnauthorizedAccessException();
        var id = await OwnStudents(gymId, actorId, revision).Select(s => (int?)s.Id).SingleOrDefaultAsync(cancellationToken);
        return id ?? throw new UnauthorizedAccessException();
    }

    /// <summary>Scopes live authority and the explicitly linked active ficha without consulting legacy account or contact fields.</summary>
    private IQueryable<Student> OwnStudents(int gymId, string actorId, Guid revision) =>
        context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId && s.IsActive &&
            context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled) &&
            context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == actorId && m.Revision == revision &&
                m.Role == AccountRole.Student && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended));

    /// <summary>Reloads tracked consent after the lock so reused scopes cannot revive an older code or grant.</summary>
    private async Task<WaitlistWhatsAppConsent?> LoadOwnAsync(int gymId, string actorId, CancellationToken cancellationToken)
    {
        var tracked = context.ChangeTracker.Entries<WaitlistWhatsAppConsent>()
            .SingleOrDefault(e => e.Entity.GymId == gymId && e.Entity.AccountId == actorId);
        if (tracked is not null)
        {
            await tracked.ReloadAsync(cancellationToken);
            return tracked.State == EntityState.Detached ? null : tracked.Entity;
        }
        var consent = await context.WaitlistWhatsAppConsents.SingleOrDefaultAsync(c => c.GymId == gymId && c.AccountId == actorId, cancellationToken);
        if (consent is not null) await context.Entry(consent).ReloadAsync(cancellationToken);
        return consent is not null && context.Entry(consent).State != EntityState.Detached ? consent : null;
    }
}
