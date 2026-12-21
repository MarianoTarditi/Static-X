using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

public interface IPaymentRepository
{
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
        string? studentName, long? paymentId, PaymentTransactionSort sort, bool descending, int skip, int take, CancellationToken cancellationToken);
    Task<PaymentSnapshot?> SnapshotAsync(int gymId, int studentId, DateOnly paidOn, CancellationToken cancellationToken);
    Task<Student?> FindOwnAsync(int gymId, string accountId, CancellationToken cancellationToken);
    Task<Payment?> FindReplayAsync(int gymId, string key, CancellationToken cancellationToken);
    Task<Payment> RegisterAsync(Payment payment, long revision, DateOnly today, CancellationToken cancellationToken);
    Task<bool> VoidAsync(int gymId, int studentId, long paymentId, string actorId, string reason, DateTimeOffset now, CancellationToken cancellationToken);
    Task<GymPassPrice> SetPriceAsync(GymPassPrice price, bool initial, CancellationToken cancellationToken);
    Task<IReadOnlyList<GymPassPrice>> PricesAsync(int gymId, CancellationToken cancellationToken);
    /// <summary>Reads name fields of the given persons for registrar display; adapters without identity data return none.</summary>
    Task<IReadOnlyList<DAL.IdentityAccount>> PersonNamesAsync(IReadOnlyCollection<string> personIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DAL.IdentityAccount>>(Array.Empty<DAL.IdentityAccount>());

    Task<IReadOnlyList<Payment>> HistoryAsync(int gymId, int studentId, int skip, int take, CancellationToken cancellationToken);
    /// <summary>Counts the student's complete payment history, voided payments included.</summary>
    Task<int> HistoryCountAsync(int gymId, int studentId, CancellationToken cancellationToken);
    Task<PaymentStudentPage> ListAsync(int gymId, string? search, PaymentStatus? status, bool? active, DateOnly today, int skip, int take, CancellationToken cancellationToken);
}
