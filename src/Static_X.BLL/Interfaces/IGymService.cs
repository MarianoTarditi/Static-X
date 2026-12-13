using BLL.DTOs.Gyms;
using BLL.DTOs.Payments;
using Entity;

namespace BLL.Services.Interfaces;

public interface IGymService
{
    Task SubmitTrialRequestAsync(SubmitGymTrialRequest request, CancellationToken cancellationToken);
    Task<GymTrialRequestPageResponse> ListTrialRequestsAsync(string actorId, bool isPlatformAdministrator, GymListRequest request, CancellationToken cancellationToken);
    Task<GymSetupResponse> ReadSetupAsync(int gymId, string actorId, Guid revision, CancellationToken ct);
    Task<GymSetupResponse> SaveSetupAsync(int gymId, string actorId, Guid revision, GymSetupRequest request, CancellationToken ct);
    Task<StudentPaymentSettings> GetStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, CancellationToken ct);
    Task<StudentPaymentSettings> UpdateStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, StudentPaymentSettings settings, CancellationToken ct);

    Task<IReadOnlyList<PassPriceResponse>?> ListPlanPricesAsync(int gymId, string actorId, Guid revision, long planId, DateOnly? after, CancellationToken ct);
    Task<GymPlanChangeStatus> SchedulePlanPriceAsync(int gymId, string actorId, Guid revision, long planId, ScheduleGymPlanPriceRequest request, CancellationToken ct);

    Task<IReadOnlyList<GymPlanResponse>> ListPlansAsync(int gymId, string actorId, Guid revision, long afterId, bool includeArchived, CancellationToken ct);
    Task<GymPlanResponse?> ReadPlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct);
    Task<(GymPlanChangeStatus Status, GymPlanResponse? Plan)> SavePlanAsync(int gymId, string actorId, Guid revision, long? planId, GymPlanRequest request, CancellationToken ct);
    Task<GymPlanChangeStatus> ArchivePlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct);
    Task<StudentGymPlanResponse?> ReadStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct);
    Task<GymPlanChangeStatus> SetStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, long? planId, CancellationToken ct);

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
    Task<GymListResponse> ListAsync(GymListRequest request, CancellationToken cancellationToken = default);
    Task<PendingAdministratorListResponse?> ListPendingAdministratorsAsync(int gymId, GymListRequest request, CancellationToken cancellationToken = default);
}
