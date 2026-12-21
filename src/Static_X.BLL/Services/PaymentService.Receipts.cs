using BLL.DTOs.Payments;
using Entity;

namespace BLL;

/// <summary>Provides printable receipts within the caller's ledger scope.</summary>
public sealed partial class PaymentService
{
    /// <summary>Validates selected scope and maps the authorized receipt projection.</summary>
    public async Task<PaymentReceiptResponse?> ReadReceiptAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long paymentId, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || !(role == AccountRole.GymAdmin || role == AccountRole.Trainer || role == AccountRole.Student) ||
            string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            throw new UnauthorizedAccessException();
        if (paymentId <= 0) throw new ArgumentOutOfRangeException(nameof(paymentId));

        var receipt = await repository.ReadReceiptAsync(gymId, role, actorId, membershipRevision, paymentId, cancellationToken);
        return receipt is null ? null : mapper.Map<PaymentReceiptResponse>(receipt);
    }
}
