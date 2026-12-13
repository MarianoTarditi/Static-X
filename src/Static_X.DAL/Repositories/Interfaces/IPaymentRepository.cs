using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

public interface IPaymentRepository
{
    Task<FeeReminderConsent?> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize, DateTimeOffset now,
        CancellationToken cancellationToken, string? senderDigest = null, string? challengeDigest = null, TimeSpan? lifetime = null) => throw new NotSupportedException();
    Task<bool> VerifyFeeReminderAsync(int gymId, string senderDigest, string challengeDigest, TimeProvider clock,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<(PaymentReminderCandidate[] Items, int TotalCount)> ReadReminderPreviewAsync(int gymId, string actorId, Guid revision,
        DateOnly[] targetDates, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<PaymentReceiptProjection?> ReadReceiptAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long paymentId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<CashClosing> Items, int TotalCount)> CashClosingHistoryAsync(int gymId, string actorId,
        Guid membershipRevision, int skip, int take, CancellationToken cancellationToken);

    Task<CashClosing> CloseCashAsync(CashClosing requested, Guid membershipRevision, DateTimeOffset fromUtc,
        DateTimeOffset toUtc, Action<IReadOnlyList<PaymentCollection>> finalize, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentCollection>> CashPreviewAsync(int gymId, string actorId, Guid membershipRevision,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>Reads recent registrations with exact selected authority; unsupported adapters fail closed.</summary>
    Task<RecentPaymentPage> RecentAsync(int gymId, string actorId, Guid membershipRevision, DateTimeOffset fromUtc,
        DateTimeOffset toUtc, int skip, int take, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();

    Task<PaymentSummary> SummaryAsync(int gymId, DateOnly today, DateOnly soonEnd, DateOnly nextMonth, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentCollection>> CollectionsAsync(int gymId, DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentCollectionDay>> CollectionDaysAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, CancellationToken cancellationToken);
    Task<PaymentTransactionPage> TransactionsAsync(int gymId, DateOnly from, DateOnly to, PaymentMethod? method, bool? isVoid,
        string? studentName, long? paymentId, int skip, int take, CancellationToken cancellationToken);
    Task<PaymentSnapshot?> SnapshotAsync(int gymId, int studentId, DateOnly paidOn, CancellationToken cancellationToken);
    Task<Student?> FindOwnAsync(int gymId, string accountId, CancellationToken cancellationToken);
    Task<Payment?> FindReplayAsync(int gymId, string key, CancellationToken cancellationToken);
    Task<Payment> RegisterAsync(Payment payment, long revision, DateOnly today, CancellationToken cancellationToken);
    Task<bool> VoidAsync(int gymId, int studentId, long paymentId, string actorId, string reason, DateTimeOffset now, CancellationToken cancellationToken);
    Task<GymPassPrice> SetPriceAsync(GymPassPrice price, bool initial, CancellationToken cancellationToken);
    Task<IReadOnlyList<GymPassPrice>> PricesAsync(int gymId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> HistoryAsync(int gymId, int studentId, int skip, int take, CancellationToken cancellationToken);
    Task<PaymentStudentPage> ListAsync(int gymId, string? search, PaymentStatus? status, DateOnly today, int skip, int take, CancellationToken cancellationToken);
}
