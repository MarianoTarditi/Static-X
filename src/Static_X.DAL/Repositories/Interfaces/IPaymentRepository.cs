using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

public interface IPaymentRepository
{
    Task<(FeeReminderActivityProjection[] Items, int TotalCount)> ReadReminderActivityAsync(int gymId, string actorId, Guid revision,
        FeeReminderAttemptState[]? states, int skip, int take, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<(bool Found, long? StartedId)> ClaimReminderAttemptAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> CompleteReminderAttemptAsync(int gymId, long simulationId, DateTimeOffset completedAt,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<(bool Found, FeeReminderDispatchClaim? Claim)> ClaimReminderDispatchAsync(int gymId, TimeProvider clock,
        Func<DateTimeOffset, (DateOnly Day, TimeOnly Time)> businessClock, Func<FeeReminderSchedule, string, TimeOnly?> stageTime,
        Func<FeeReminderConsent, bool> canUseRecipient, string senderWabaId, string senderPhoneNumberId,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> CompleteReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference, FeeReminderDeliveryOutcome outcome,
        string? providerMessageId, DateTimeOffset completedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> AbandonReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference, DateTimeOffset completedAt,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> ReleaseReminderDispatchAsync(int gymId, long simulationId, Guid deliveryReference,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> RecordReminderDeliveryStatusAsync(int gymId, Guid deliveryReference, string wabaId, string phoneNumberId,
        string messageId, FeeReminderDeliveryEvidence evidence, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<int?> RecordScheduledReminderSimulationAsync(int gymId, DateOnly businessDate, string phase,
        DateOnly[] targetDates, Func<PaymentReminderCandidate, string> classify, Func<FeeReminderSchedule, TimeOnly?> dueTime,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<FeeReminderSchedule> ReadReminderScheduleAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task SaveReminderScheduleAsync(FeeReminderSchedule schedule, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<int?> RecordReminderSimulationAsync(int gymId, string actorId, Guid revision, DateOnly businessDate, string phase,
        DateOnly[] targetDates, Func<PaymentReminderCandidate, string> classify, Func<FeeReminderSchedule, TimeOnly?> scheduledTime,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<(FeeReminderSimulation[] Items, int TotalCount)> ReadReminderSimulationHistoryAsync(int gymId, string actorId, Guid revision,
        int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<FeeReminderConsent?> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize, DateTimeOffset now,
        CancellationToken cancellationToken, string? senderDigest = null, string? challengeDigest = null, TimeSpan? lifetime = null) => throw new NotSupportedException();
    Task<bool> VerifyFeeReminderAsync(int gymId, string senderDigest, string challengeDigest, TimeProvider clock,
        Func<FeeReminderConsent, string> protectRecipient, CancellationToken cancellationToken) => throw new NotSupportedException();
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
