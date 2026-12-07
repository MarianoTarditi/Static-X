using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Leases and fences contact-free notice processing without holding locks during transport.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Claims one due notice or recovers an abandoned lease under the existing gym mutex.</summary>
    public async Task<ClassWaitlistNoticeClaim?> ClaimWaitlistNoticeAsync(int gymId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return null;
        var now = clock.GetUtcNow().ToUniversalTime();
        var notice = await DueNotices(gymId, now).FirstOrDefaultAsync(cancellationToken);
        if (notice is null) return null;
        // Refresh previously tracked state too: claims never inherit facts from a previous transaction.
        await context.Entry(notice).ReloadAsync(cancellationToken);
        if (!await NoticeOfferIsLiveAsync(notice.GymId, notice.OfferId, now, cancellationToken))
            FinishNotice(notice, ClassWaitlistNoticeState.Suppressed, now);
        else if (notice.Attempts >= 3)
            FinishNotice(notice, ClassWaitlistNoticeState.Exhausted, now);
        else
        {
            notice.State = ClassWaitlistNoticeState.Processing;
            notice.Attempts++;
            notice.LeaseId = Guid.NewGuid();
            notice.LeaseExpiresAt = now.AddMinutes(1);
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        // Terminal work still consumes one bounded batch iteration, but cannot invoke transport.
        return new ClassWaitlistNoticeClaim(gymId, notice.OfferId, notice.LeaseId ?? Guid.Empty);
    }

    /// <summary>Bounds polling in storage, preserving canonical UTC precision on SQLite as for live holds.</summary>
    private IQueryable<ClassWaitlistNotice> DueNotices(int gymId, DateTimeOffset now)
    {
        if (context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            return context.ClassWaitlistNotices.FromSqlInterpolated($"SELECT * FROM ClassWaitlistNotices WHERE GymId = {gymId} AND ((State = 0 AND NextAttemptAt <= {now}) OR (State = 1 AND LeaseExpiresAt <= {now})) ORDER BY NextAttemptAt, OfferId LIMIT 1");
        return context.ClassWaitlistNotices.Where(n => n.GymId == gymId &&
            ((n.State == ClassWaitlistNoticeState.Pending && n.NextAttemptAt <= now) ||
             (n.State == ClassWaitlistNoticeState.Processing && n.LeaseExpiresAt <= now)))
            .OrderBy(n => n.NextAttemptAt).ThenBy(n => n.OfferId).Take(1);
    }

    /// <summary>Rechecks the current lease and strict live offer immediately before simulated transport.</summary>
    public async Task<bool> RecheckWaitlistNoticeAsync(ClassWaitlistNoticeClaim claim, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, claim.GymId, cancellationToken) != 1) return false;
        var now = clock.GetUtcNow().ToUniversalTime();
        var notice = await FindNoticeClaimAsync(claim, now, cancellationToken);
        if (notice is null) return false;
        var live = await NoticeOfferIsLiveAsync(claim.GymId, claim.OfferId, now, cancellationToken);
        if (!live)
        {
            FinishNotice(notice, ClassWaitlistNoticeState.Suppressed, now);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return live;
    }

    /// <summary>Records simulated success or bounded retry only for the still-current unexpired claim.</summary>
    public async Task<bool> CompleteWaitlistNoticeAsync(ClassWaitlistNoticeClaim claim, bool simulated, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, claim.GymId, cancellationToken) != 1) return false;
        var now = clock.GetUtcNow().ToUniversalTime();
        var notice = await FindNoticeClaimAsync(claim, now, cancellationToken);
        if (notice is null) return false;
        if (!await NoticeOfferIsLiveAsync(claim.GymId, claim.OfferId, now, cancellationToken))
            FinishNotice(notice, ClassWaitlistNoticeState.Suppressed, now);
        else if (simulated || notice.Attempts >= 3)
            FinishNotice(notice, simulated ? ClassWaitlistNoticeState.Simulated : ClassWaitlistNoticeState.Exhausted, now);
        else
        {
            notice.State = ClassWaitlistNoticeState.Pending;
            notice.NextAttemptAt = now.AddMinutes(1);
            notice.LeaseId = null;
            notice.LeaseExpiresAt = null;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Loads a claim by tenant and fence, rejecting expired or replaced workers.</summary>
    private async Task<ClassWaitlistNotice?> FindNoticeClaimAsync(ClassWaitlistNoticeClaim claim, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var notice = await context.ClassWaitlistNotices.SingleOrDefaultAsync(n => n.GymId == claim.GymId && n.OfferId == claim.OfferId,
            cancellationToken);
        if (notice is null) return null;
        await context.Entry(notice).ReloadAsync(cancellationToken);
        return notice.State == ClassWaitlistNoticeState.Processing && notice.LeaseId == claim.LeaseId && notice.LeaseExpiresAt > now
            ? notice : null;
    }

    /// <summary>Checks offer lifecycle and current verified same-gym ficha/account consent without selecting contact data.</summary>
    private Task<bool> NoticeOfferIsLiveAsync(int gymId, Guid offerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        LiveHolds(gymId, now).AnyAsync(h => h.Id == offerId &&
            context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled) &&
            context.ClassWaitlistEntries.Any(e => e.GymId == gymId && e.Id == h.EntryId && e.ClosedAt == null) &&
            context.WaitlistWhatsAppConsents.Any(c => c.GymId == gymId && c.StudentId == h.StudentId &&
                c.VerifiedAt != null && c.ChallengeDigest == null &&
                context.Alumnos.Any(s => s.GymId == gymId && s.Id == h.StudentId && s.IsActive && s.AccountId == c.AccountId) &&
                context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == c.AccountId && m.Revision == c.MembershipRevision &&
                    m.Role == AccountRole.Student && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended)) &&
            context.GymClassSessions.Any(s => s.GymId == gymId && s.Id == h.ClassId && !s.IsCancelled && s.StartsAt > now), cancellationToken);

    /// <summary>Closes a notice while removing every reclaimable lease field.</summary>
    private static void FinishNotice(ClassWaitlistNotice notice, ClassWaitlistNoticeState state, DateTimeOffset now)
    {
        notice.State = state;
        notice.CompletedAt = now;
        notice.LeaseId = null;
        notice.LeaseExpiresAt = null;
    }
}
