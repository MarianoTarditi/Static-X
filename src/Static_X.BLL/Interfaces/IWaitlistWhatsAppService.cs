using BLL.DTOs.Classes;

namespace BLL.Services.Interfaces;

public interface IWaitlistWhatsAppService
{
    Task<WaitlistWhatsAppStatusResponse> ReadAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<WaitlistWhatsAppChallengeResponse> StartAsync(int gymId, string actorId, Guid revision, WaitlistWhatsAppStartRequest request, CancellationToken cancellationToken);
    Task RevokeAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
}
