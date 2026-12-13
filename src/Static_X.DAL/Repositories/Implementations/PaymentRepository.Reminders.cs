using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads reminder candidates and their current authorization and verification status.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Pages current coverage candidates and checks purpose-specific consent against their live membership.</summary>
    public async Task<(PaymentReminderCandidate[] Items, int TotalCount)> ReadReminderPreviewAsync(int gymId, string actorId, Guid revision,
        DateOnly[] targetDates, int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedRecentGymQuery(gymId, actorId, revision);
        var validPayments = context.Payments.AsNoTracking().Where(p => p.GymId == gymId && p.VoidedAt == null);
        var candidates = from payment in validPayments
                         join student in context.Alumnos.AsNoTracking() on new { payment.GymId, payment.StudentId }
                             equals new { student.GymId, StudentId = student.Id }
                         where student.IsActive && targetDates.Contains(payment.CoverageEndExclusive) &&
                             !validPayments.Any(next => next.StudentId == payment.StudentId && next.Sequence > payment.Sequence)
                         select new { student.Id, student.FirstName, student.LastName, student.AccountId, Date = payment.CoverageEndExclusive };
        var count = await authority.Select(_ => (int?)candidates.Count()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var validConsents = from consent in context.Set<FeeReminderConsent>()
                            join member in context.GymMemberships on new { consent.GymId, consent.AccountId }
                                equals new { member.GymId, member.AccountId }
                            where consent.GymId == gymId && consent.RevokedAt == null && consent.MembershipRevision == member.Revision &&
                                member.Role == AccountRole.Student && member.IsAccepted && member.IsEnabled && !member.IsBlocked && !member.StudentAccessSuspended
                            select consent;
        var items = await candidates.Where(_ => authority.Any()).OrderBy(row => row.Date).ThenBy(row => row.Id)
            .Skip(skip).Take(take).Select(row => new PaymentReminderCandidate(row.Id, row.FirstName + " " + row.LastName, row.Date,
                validConsents.Any(consent => consent.StudentId == row.Id && consent.AccountId == row.AccountId),
                validConsents.Any(consent => consent.StudentId == row.Id && consent.AccountId == row.AccountId &&
                    consent.VerifiedAt != null && consent.SenderDigest != null && consent.ChallengeDigest == null)))
            .ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, count);
    }
}
