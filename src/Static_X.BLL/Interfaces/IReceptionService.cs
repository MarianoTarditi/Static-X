using BLL.DTOs.Reception;
using Entity;

namespace BLL.Services.Interfaces;

public interface IReceptionService
{
    Task<ReceptionHistoryResponse> GetHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionHistoryRequest request, CancellationToken cancellationToken);

    Task<ReceptionPassResponse?> IssuePassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RedeemPassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionPassRequest request, CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken);
}
