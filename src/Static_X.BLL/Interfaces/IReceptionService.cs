using BLL.DTOs.Reception;
using Entity;

namespace BLL.Services.Interfaces;

public interface IReceptionService
{
    Task<ReceptionHistoryResponse> GetHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionHistoryRequest request, CancellationToken cancellationToken);

    Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken);
}
