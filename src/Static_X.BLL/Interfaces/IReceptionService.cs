using BLL.DTOs.Reception;
using Entity;

namespace BLL.Services.Interfaces;

public interface IReceptionService
{
    Task<ReceptionDniResponse> RecordDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, ReceptionDniRequest request,
        CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<DayPassPriceSettings> GetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken ct);
    Task<DayPassPriceSettings> SetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, DayPassPriceSettings request, CancellationToken ct);
    Task<DayPassReceiptResponse?> SellDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, int studentId, SellDayPassRequest request, CancellationToken ct);
    Task<DayPassReceiptResponse?> ReadDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, long id, CancellationToken ct);

    Task<ReceptionOfflineRecordResponse?> ReceiveOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        Guid deviceId, Guid eventId, ReceptionOfflineRecordRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceptionOfflineRecordResponse>> ListPendingOfflineAsync(int gymId, AccountRole role, string actorId,
        Guid revision, long afterId, CancellationToken cancellationToken);
    Task<ReceptionOfflineRecordResponse?> ReviewOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long id, ReceptionOfflineReviewRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceptionOccupantResponse>> ListOccupantsAsync(int gymId, AccountRole role, string actorId, Guid revision,
        int afterStudentId, CancellationToken cancellationToken);
    Task<bool> RecordExitAsync(int gymId, AccountRole role, string actorId, Guid revision, long visitId, CancellationToken cancellationToken);

    Task<ReceptionDeviceRegistrationResponse> RegisterDeviceAsync(int gymId, string actorId, Guid revision,
        RegisterReceptionDeviceRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceptionDeviceResponse>> ListDevicesAsync(int gymId, string actorId, Guid revision, int page, CancellationToken cancellationToken);
    Task<ReceptionDeviceResponse?> ReadDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId, CancellationToken cancellationToken);
    Task<bool> RevokeDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId, CancellationToken cancellationToken);
    Task<bool> RecordDeviceContactAsync(Guid deviceId, string token, CancellationToken cancellationToken);

    Task<ReceptionPaymentLinkStatus> LinkPaymentAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long attemptId, long paymentId, CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RecordExceptionAsync(int gymId, string actorId, Guid revision, int studentId,
        CancellationToken cancellationToken);

    Task<ReceptionGraceSettingsResponse> ReadGraceDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<ReceptionGraceSettingsResponse> SetGraceDaysAsync(int gymId, string actorId, Guid revision,
        ReceptionGraceSettingsRequest request, CancellationToken cancellationToken);

    Task<ReceptionReportResponse> GetReportAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionReportRequest request, CancellationToken cancellationToken);

    Task<ReceptionSummaryResponse> GetSummaryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken);

    Task<ReceptionHistoryResponse> GetHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionHistoryRequest request, CancellationToken cancellationToken);

    Task<ReceptionPassResponse?> IssuePassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RedeemPassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionPassRequest request, CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken);
}
