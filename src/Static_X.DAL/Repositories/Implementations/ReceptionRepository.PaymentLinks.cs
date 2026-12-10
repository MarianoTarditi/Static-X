using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Records explicit payment attribution without modifying past admission decisions.</summary>
public sealed partial class ReceptionRepository
{
    /// <summary>Links one rejected attempt to one valid payment under the shared gym lock.</summary>
    public async Task<ReceptionPaymentLinkStatus> LinkPaymentAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long attemptId, long paymentId, DateOnly businessDate, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        DateTimeOffset linkedAt, CancellationToken cancellationToken)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer)) throw new UnauthorizedAccessException();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(gymId, role, actorId, revision, cancellationToken);

        var links = context.Set<ReceptionPaymentLink>().AsNoTracking().Where(row => row.GymId == gymId);
        if (await links.AnyAsync(row => row.AttemptId == attemptId && row.PaymentId == paymentId, cancellationToken))
            return ReceptionPaymentLinkStatus.Linked;

        var pair = await (from attempt in context.ReceptionAttempts
                          join payment in context.Payments on new { attempt.GymId, attempt.StudentId }
                              equals new { payment.GymId, payment.StudentId }
                          where attempt.GymId == gymId && attempt.Id == attemptId && payment.Id == paymentId
                          select new { attempt.StudentId, attempt.BusinessDate, attempt.Reason, attempt.OccurredAt,
                              payment.CreatedAt, payment.VoidedAt }).SingleOrDefaultAsync(cancellationToken);
        if (pair is null) return ReceptionPaymentLinkStatus.NotFound;
        if (pair.BusinessDate != businessDate || pair.Reason is not (ReceptionReason.NoPayment or ReceptionReason.CoverageExpired) ||
            pair.VoidedAt is not null || pair.CreatedAt < pair.OccurredAt || pair.CreatedAt < fromUtc || pair.CreatedAt >= toUtc ||
            await links.AnyAsync(row => row.AttemptId == attemptId || row.PaymentId == paymentId, cancellationToken))
            return ReceptionPaymentLinkStatus.Conflict;

        context.Set<ReceptionPaymentLink>().Add(new ReceptionPaymentLink
        {
            GymId = gymId, StudentId = pair.StudentId, AttemptId = attemptId, PaymentId = paymentId,
            LinkedBy = actorId, LinkedAt = linkedAt
        });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ReceptionPaymentLinkStatus.Linked;
    }
}
