using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists a student's purpose-specific authorization for fee reminders.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Reads or updates the caller's own consent under the gym lock without using payment coverage.</summary>
    public async Task<FeeReminderConsent?> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize, DateTimeOffset now,
        CancellationToken cancellationToken, string? senderDigest = null, string? challengeDigest = null, TimeSpan? lifetime = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) throw new UnauthorizedAccessException();
        var studentId = await OwnFeeReminderStudent(gymId, actorId, revision).SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();

        var rows = context.Set<FeeReminderConsent>();
        var tracked = rows.Local.FirstOrDefault(row => row.GymId == gymId && row.AccountId == actorId);
        if (tracked is not null) context.Entry(tracked).State = EntityState.Detached;
        var consent = await rows.SingleOrDefaultAsync(row => row.GymId == gymId && row.AccountId == actorId, cancellationToken);
        var active = consent is { RevokedAt: null } && consent.StudentId == studentId && consent.MembershipRevision == revision;
        if (challengeDigest is not null)
        {
            if (!active || consent is null) throw new InvalidOperationException("Fee reminder authorization is required.");
            ClearFeeReminderVerification(consent);
            consent.SenderDigest = senderDigest;
            consent.ChallengeDigest = challengeDigest;
            consent.ChallengeExpiresAt = now.Add(lifetime!.Value);
            await context.SaveChangesAsync(cancellationToken);
        }
        else if (authorize == true && !active)
        {
            if (consent is null)
            {
                consent = new FeeReminderConsent { GymId = gymId, AccountId = actorId };
                rows.Add(consent);
            }
            consent.StudentId = studentId;
            consent.MembershipRevision = revision;
            consent.GrantedAt = now;
            consent.RevokedAt = null;
            ClearFeeReminderVerification(consent);
            active = true;
            await context.SaveChangesAsync(cancellationToken);
        }
        else if (authorize == false && consent is { RevokedAt: null })
        {
            consent.RevokedAt = now;
            ClearFeeReminderVerification(consent);
            active = false;
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return active ? consent : null;
    }

    /// <summary>Consumes unexpired proof from the bound sender and gym only while the authorization remains live.</summary>
    public async Task<bool> VerifyFeeReminderAsync(int gymId, string senderDigest, string challengeDigest, TimeProvider clock,
        Func<FeeReminderConsent, string> protectRecipient, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken) != 1) return false;
        var consent = await context.Set<FeeReminderConsent>().SingleOrDefaultAsync(row => row.GymId == gymId &&
            row.ChallengeDigest == challengeDigest, cancellationToken);
        if (consent is null) return false;
        await context.Entry(consent).ReloadAsync(cancellationToken);
        var now = clock.GetUtcNow();
        if (context.Entry(consent).State == EntityState.Detached || consent.RevokedAt is not null ||
            consent.ChallengeDigest != challengeDigest || consent.SenderDigest != senderDigest ||
            consent.ChallengeExpiresAt is not { } expires || now >= expires ||
            !await OwnFeeReminderStudent(gymId, consent.AccountId, consent.MembershipRevision).AnyAsync(id => id == consent.StudentId, cancellationToken))
            return false;
        consent.ProtectedRecipient = protectRecipient(consent);
        consent.ChallengeDigest = null;
        consent.ChallengeExpiresAt = null;
        consent.VerifiedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Scopes the explicitly linked active student to the selected membership revision.</summary>
    private IQueryable<int?> OwnFeeReminderStudent(int gymId, string actorId, Guid revision) => from member in context.GymMemberships
                               join gym in context.Gimnasios on member.GymId equals gym.Id
                               join student in context.Alumnos on new { member.GymId, AccountId = (string?)member.AccountId }
                                   equals new { student.GymId, student.AccountId }
                               where gym.Id == gymId && gym.IsEnabled && student.IsActive && member.AccountId == actorId &&
                                   member.Revision == revision && member.Role == AccountRole.Student && member.IsAccepted && member.IsEnabled &&
                                   !member.IsBlocked && !member.StudentAccessSuspended
                               select (int?)student.Id;

    /// <summary>Invalidates the previous sender binding and any outstanding challenge.</summary>
    private static void ClearFeeReminderVerification(FeeReminderConsent consent)
    {
        consent.SenderDigest = null;
        consent.ChallengeDigest = null;
        consent.ChallengeExpiresAt = null;
        consent.VerifiedAt = null;
        consent.ProtectedRecipient = null;
    }
}
