using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists irreversible dispatch attempts under the existing tenant mutex, separately from simulation leases.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Reads one pristine pending notice and transient consent evidence without reconstructing any number.</summary>
    public async Task<ClassWaitlistDispatchBinding?> ReadWaitlistDispatchAsync(int gymId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var notice = await DispatchCandidates(gymId, now).AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (notice is null) return null;
        var hold = await context.ClassWaitlistHolds.AsNoTracking()
            .SingleAsync(h => h.GymId == gymId && h.Id == notice.OfferId, cancellationToken);
        var consent = await context.WaitlistWhatsAppConsents.AsNoTracking()
            .SingleOrDefaultAsync(c => c.GymId == gymId && c.StudentId == hold.StudentId, cancellationToken);
        return new ClassWaitlistDispatchBinding(gymId, notice.OfferId, hold.StudentId,
            consent?.AccountId ?? string.Empty, consent?.MembershipRevision ?? Guid.Empty, consent?.SenderDigest ?? string.Empty);
    }

    /// <summary>Bounds pristine dispatch polling independently of simulation leases and retry schedules.</summary>
    private IQueryable<ClassWaitlistNotice> DispatchCandidates(int gymId, DateTimeOffset now)
    {
        if (context.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            return context.ClassWaitlistNotices.FromSqlInterpolated($"SELECT * FROM ClassWaitlistNotices WHERE GymId = {gymId} AND State = 0 AND Attempts = 0 AND NextAttemptAt <= {now} ORDER BY NextAttemptAt, OfferId LIMIT 1");
        return context.ClassWaitlistNotices.Where(n => n.GymId == gymId && n.State == ClassWaitlistNoticeState.Pending &&
            n.Attempts == 0 && n.NextAttemptAt <= now).OrderBy(n => n.NextAttemptAt).ThenBy(n => n.OfferId).Take(1);
    }

    /// <summary>Claims and durably marks a possible invocation only after fresh exact consent, offer and recipient checks.</summary>
    public async Task<Guid?> BeginWaitlistDispatchAsync(ClassWaitlistDispatchBinding binding, bool recipientMatches,
        CancellationToken cancellationToken, ClassWaitlistDispatchIdentity? sendingIdentity = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, binding.GymId, cancellationToken) != 1) return null;
        var now = clock.GetUtcNow().ToUniversalTime();
        var notice = await context.ClassWaitlistNotices.SingleOrDefaultAsync(n => n.GymId == binding.GymId && n.OfferId == binding.OfferId,
            cancellationToken);
        if (notice is null) return null;
        await context.Entry(notice).ReloadAsync(cancellationToken);
        if (notice.State != ClassWaitlistNoticeState.Pending || notice.Attempts != 0 || notice.NextAttemptAt > now) return null;
        var exact = recipientMatches && await NoticeOfferIsLiveAsync(binding.GymId, binding.OfferId, now, cancellationToken) &&
            await context.ClassWaitlistHolds.AnyAsync(h => h.GymId == binding.GymId && h.Id == binding.OfferId && h.StudentId == binding.StudentId,
                cancellationToken) &&
            await context.WaitlistWhatsAppConsents.AnyAsync(c => c.GymId == binding.GymId && c.StudentId == binding.StudentId &&
                c.AccountId == binding.AccountId && c.MembershipRevision == binding.MembershipRevision &&
                c.SenderDigest == binding.SenderDigest && c.VerifiedAt != null && c.ChallengeDigest == null, cancellationToken);
        if (!exact) FinishNotice(notice, ClassWaitlistNoticeState.Suppressed, now);
        else
        {
            notice.State = ClassWaitlistNoticeState.DispatchStarted;
            notice.Attempts = 1;
            notice.LeaseId = Guid.NewGuid();
            notice.LeaseExpiresAt = null;
            notice.DispatchStartedAt = now;
            notice.DispatchWabaId = sendingIdentity?.WabaId;
            notice.DispatchPhoneNumberId = sendingIdentity?.PhoneNumberId;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return exact ? notice.LeaseId : null;
    }

    /// <summary>Records the observed outcome for the exact attempt without erasing it on later consent or offer revocation.</summary>
    public async Task<bool> CompleteWaitlistDispatchAsync(int gymId, Guid offerId, Guid attemptId,
        ClassWaitlistDispatchResult observation, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var notice = await context.ClassWaitlistNotices.SingleOrDefaultAsync(n => n.GymId == gymId && n.OfferId == offerId, cancellationToken);
        if (notice is null) return false;
        await context.Entry(notice).ReloadAsync(cancellationToken);
        if (notice.State != ClassWaitlistNoticeState.DispatchStarted || notice.LeaseId != attemptId || attemptId == Guid.Empty) return false;
        notice.State = observation.Outcome switch
        {
            ClassWaitlistDispatchOutcome.Accepted => ClassWaitlistNoticeState.ProviderAccepted,
            ClassWaitlistDispatchOutcome.Rejected => ClassWaitlistNoticeState.ProviderRejected,
            _ => ClassWaitlistNoticeState.DispatchAmbiguous
        };
        notice.ProviderMessageId = observation.MessageId;
        // Callback and HTTP evidence have separate owners; neither can overwrite the other's identifier or facts.
        if (notice.StatusMessageId is not null &&
            (observation.Outcome == ClassWaitlistDispatchOutcome.Rejected ||
             observation.MessageId is not null && !string.Equals(observation.MessageId, notice.StatusMessageId, StringComparison.Ordinal)))
            notice.StatusConflict = true;
        notice.CompletedAt = clock.GetUtcNow().ToUniversalTime();
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
