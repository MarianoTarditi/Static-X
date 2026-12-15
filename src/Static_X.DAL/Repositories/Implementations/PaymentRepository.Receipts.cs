using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads a minimal receipt without loading payment or identity entities.</summary>
public sealed partial class PaymentRepository
{
    /// <summary>Enforces live selected membership and explicit student ownership in the receipt query.</summary>
    public Task<PaymentReceiptProjection?> ReadReceiptAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long paymentId, CancellationToken cancellationToken) =>
        (from payment in context.Payments
         join student in context.Alumnos on new { payment.GymId, payment.StudentId }
             equals new { student.GymId, StudentId = student.Id }
         join gym in context.Gimnasios on payment.GymId equals gym.Id
         where payment.GymId == gymId && payment.Id == paymentId && gym.IsEnabled &&
             (role == AccountRole.GymAdmin || role == AccountRole.Trainer ||
                 (role == AccountRole.Student && student.AccountId == actorId && student.IsActive)) &&
             context.GymMemberships.Any(membership => membership.GymId == gymId && membership.AccountId == actorId &&
                 membership.Role == role && membership.Revision == membershipRevision && membership.IsAccepted &&
                 membership.IsEnabled && !membership.IsBlocked && !membership.StudentAccessSuspended)
         select new PaymentReceiptProjection
         {
             Id = payment.Id,
             GymName = gym.DisplayName ?? gym.Name,
             StudentName = student.FirstName + " " + student.LastName,
             PaidOn = payment.PaidOn,
             RegisteredAt = payment.CreatedAt,
             Method = payment.Method,
              AmountCents = payment.AmountCents,
              EnrollmentFeeCents = payment.EnrollmentFeeCents,
              CashDiscountCents = payment.CashDiscountCents,
             CoverageStart = payment.CoverageStart,
             ExtensionStart = payment.ExtensionStart,
             CoverageEndExclusive = payment.CoverageEndExclusive,
             IsVoid = payment.VoidedAt != null
         }).SingleOrDefaultAsync(cancellationToken);
}
