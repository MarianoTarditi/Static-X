using BLL.DTOs.Classes;

namespace BLL.Services.Interfaces;

/// <summary>Records evidence only for the authenticated configured tenant and frozen exact sending identity.</summary>
public interface IClassWaitlistDispatchStatusService
{
    Task<bool> RecordAsync(int trustedGymId, ClassWaitlistDispatchStatusRequest request, CancellationToken cancellationToken);
}
