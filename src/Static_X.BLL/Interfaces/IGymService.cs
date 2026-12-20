using BLL.DTOs.Gyms;
using BLL.DTOs.Payments;
using Entity;

namespace BLL.Services.Interfaces;

public interface IGymService
{
    Task SubmitTrialRequestAsync(SubmitGymTrialRequest request, CancellationToken cancellationToken);
    Task<GymTrialRequestPageResponse> ListTrialRequestsAsync(string actorId, bool isPlatformAdministrator, GymListRequest request, CancellationToken cancellationToken);



    Task<GymLogoResponse?> GetLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task ReplaceLogoAsync(int gymId, string actorId, Guid revision, GymLogoUpload upload, CancellationToken cancellationToken);
    Task DeleteLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<GymProfileSettingsResponse> GetProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<GymProfileSettingsResponse> UpdateProfileAsync(int gymId, string actorId, Guid revision, GymProfileSettingsRequest request, CancellationToken cancellationToken);
    Task<GymAdministratorListResponse?> ListAdministratorsAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default);
    Task<GymSubscriptionResponse?> GetSubscriptionAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymListRequest request, CancellationToken cancellationToken = default);
    Task<GymSubscriptionEntryResponse?> ExecuteSubscriptionAsync(int gymId, string actorId, bool isPlatformAdministrator,
        GymSubscriptionRequest request, CancellationToken cancellationToken = default);
    Task<GymResponse> AddAsync(CreateGymRequest request, CancellationToken cancellationToken = default);
    Task<GymListResponse> ListAsync(GymDirectoryRequest request, CancellationToken cancellationToken = default);
    Task<PendingAdministratorListResponse?> ListPendingAdministratorsAsync(int gymId, GymListRequest request, CancellationToken cancellationToken = default);
}
