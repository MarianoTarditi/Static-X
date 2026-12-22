using BLL.DTOs.Reception;
using Entity;

namespace BLL.Services.Interfaces;

public interface IReceptionService
{
    Task<ReceptionDniResponse> RecordDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, ReceptionDniRequest request,
        CancellationToken cancellationToken) => throw new UnauthorizedAccessException();

    Task<ReceptionWarningSettingsResponse> ReadWarningDaysAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<ReceptionWarningSettingsResponse> SetWarningDaysAsync(int gymId, AccountRole role, string actorId, Guid revision,
        ReceptionWarningSettingsRequest request, CancellationToken cancellationToken);

    Task<ReceptionReportResponse> GetReportAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionReportRequest request, CancellationToken cancellationToken);

    Task<ReceptionSummaryResponse> GetSummaryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken);

    Task<ReceptionHistoryResponse> GetHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionHistoryRequest request, CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken);
}
