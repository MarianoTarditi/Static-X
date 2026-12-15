using BLL.DTOs.Payments;
using BLL.DTOs.Students;
using Entity;

namespace BLL.Services.Interfaces;

public interface IPaymentService
{
    Task<bool> RunScheduledReminderSimulationsAsync(int gymId, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task ProcessReminderAttemptsAsync(int gymId, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<ReminderActivityResponse> ReadReminderActivityAsync(int gymId, string actorId, Guid revision,
        ReminderActivityRequest request, CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<FeeReminderScheduleSettings> ReadReminderScheduleAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task SaveReminderScheduleAsync(int gymId, string actorId, Guid revision, FeeReminderScheduleSettings request,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<int?> RecordReminderSimulationAsync(int gymId, string actorId, Guid revision, RecordReminderSimulationRequest request,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<ReminderSimulationHistoryResponse> ReadReminderSimulationHistoryAsync(int gymId, string actorId, Guid revision,
        CashClosingHistoryRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<FeeReminderConsentResponse> FeeReminderConsentAsync(int gymId, string actorId, Guid revision, bool? authorize,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<FeeReminderChallengeResponse> StartFeeReminderVerificationAsync(int gymId, string actorId, Guid revision,
        FeeReminderVerificationRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> VerifyFeeReminderAsync(int trustedGymId, string sender, string challenge, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<bool> RecordReminderDeliveryStatusAsync(int trustedGymId, FeeReminderDeliveryStatusRequest request,
        CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<PaymentReminderPreviewResponse> ReadReminderPreviewAsync(int gymId, string actorId, Guid revision,
        PaymentReminderPreviewRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<PaymentReceiptResponse?> ReadReceiptAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long paymentId, CancellationToken cancellationToken);

    Task<CashClosingPageResponse> CashClosingHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CashClosingHistoryRequest request, CancellationToken cancellationToken);

    Task<CashClosingResponse> CloseCashAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CashClosingRequest request, CancellationToken cancellationToken);

    Task<CashPreviewResponse> CashPreviewAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken);

    Task<RecentPaymentPageResponse> RecentAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        RecentPaymentRequest request, CancellationToken cancellationToken);
    Task<PaymentSummaryResponse> SummaryAsync(int gymId, AccountRole role, CancellationToken cancellationToken);
    Task<PaymentCollectionResponse> CollectionsAsync(int gymId, AccountRole role, PaymentCollectionRequest request, CancellationToken cancellationToken);
    Task<PaymentCollectionsReportResponse> CollectionsReportAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        PaymentCollectionRequest request, CancellationToken cancellationToken);
    Task<PaymentTransactionPageResponse> TransactionsAsync(int gymId, AccountRole role, PaymentTransactionRequest request, CancellationToken cancellationToken);
    Task<PaymentPreviewResponse> PreviewAsync(int gymId, AccountRole role, string actorId, int studentId, PaymentPreviewRequest request, CancellationToken cancellationToken);
    Task<PaymentResponse> RegisterAsync(int gymId, AccountRole role, string actorId, int studentId, RegisterPaymentRequest request, CancellationToken cancellationToken);
    Task<PassPriceResponse> SetPriceAsync(int gymId, AccountRole role, string actorId, SetPassPriceRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<PassPriceResponse>> PricesAsync(int gymId, AccountRole role, CancellationToken cancellationToken);
    Task<bool> VoidAsync(int gymId, AccountRole role, string actorId, int studentId, long paymentId, VoidPaymentRequest request, CancellationToken cancellationToken);
    Task<PaymentListResponse> ListAsync(int gymId, AccountRole role, PaymentListRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentResponse>> HistoryAsync(int gymId, AccountRole role, string actorId, int? studentId, PaymentListRequest request, CancellationToken cancellationToken);
    Task<StudentResponse?> OwnProfileAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken);
    Task<PaymentStudentResponse?> OwnCoverageAsync(int gymId, AccountRole role, string accountId, CancellationToken cancellationToken);
    Task<bool> HasCoverageAsync(int gymId, string accountId, CancellationToken cancellationToken);
}
