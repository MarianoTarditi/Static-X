using Entity;
using DAL.Repositories.Models;

namespace DAL.Repositories.Interfaces;

public interface IGymRepository
{
    Task AddTrialRequestAsync(GymTrialRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<(GymTrialRequest[] Items, int TotalCount)> ListTrialRequestsAsync(string actorId, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
    Task<GymSetupProgress?> ReadSetupProgressAsync(int gymId, string actorId, Guid revision, CancellationToken ct);
    Task<GymSetupProgress> SaveSetupProgressAsync(int gymId, string actorId, Guid revision, string step, DateTimeOffset now, CancellationToken ct);
    Task<Gym> WriteStudentPaymentSettingsAsync(int gymId, string actorId, Guid revision, long enrollmentFeeCents, int cashDiscountBasisPoints, CancellationToken ct);

    Task<IReadOnlyList<GymPassPrice>?> ReadPlanPricesAsync(int gymId, string actorId, Guid revision, long planId, DateOnly? after, CancellationToken ct);
    Task<GymPlanChangeStatus> SchedulePlanPriceAsync(string actorId, Guid revision, GymPassPrice price, CancellationToken ct);

    Task<IReadOnlyList<GymPlan>> ReadPlansAsync(int gymId, string actorId, Guid revision, long afterId, bool includeArchived, CancellationToken ct);
    Task<GymPlan?> ReadPlanAsync(int gymId, string actorId, Guid revision, long planId, CancellationToken ct);
    Task<(GymPlanChangeStatus Status, GymPlan? Plan)> SavePlanAsync(int gymId, string actorId, Guid revision, long? planId, GymPlan details, CancellationToken ct);
    Task<GymPlanChangeStatus> ArchivePlanAsync(int gymId, string actorId, Guid revision, long planId, DateTimeOffset now, CancellationToken ct);
    Task<(bool StudentExists, GymPlan? Plan)> ReadStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, CancellationToken ct);
    Task<GymPlanChangeStatus> SetStudentPlanAsync(int gymId, string actorId, Guid revision, int studentId, long? planId, CancellationToken ct);

    Task<GymLogo?> ReadLogoAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task WriteLogoAsync(int gymId, string actorId, Guid revision, GymLogo? replacement, CancellationToken cancellationToken);
    Task<Gym> ReadProfileAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<Gym> WriteProfileAsync(int gymId, string actorId, Guid revision, Gym settings, CancellationToken cancellationToken);
    Task<GymAdministratorPage?> ListAdministratorsAsync(int gymId, string actorId, int offset, int pageSize, CancellationToken cancellationToken);
    Task<GymSubscriptionSnapshot?> ReadSubscriptionAsync(int gymId, string actorId, int offset, int pageSize, int paymentYear, CancellationToken cancellationToken);
    Task<GymSubscriptionEntry?> CommitSubscriptionAsync(int gymId, string actorId, Guid requestKey,
        Func<GymSubscriptionSnapshot, GymSubscriptionCommit> calculate, CancellationToken cancellationToken);
    Task<Gym> AddAsync(Gym gym, CancellationToken cancellationToken);
    Task<GymPage> ListAsync(int offset, int pageSize, CancellationToken cancellationToken);
    Task<PendingAdministratorPage?> ListPendingAdministratorsAsync(int gymId, int offset, int pageSize, CancellationToken cancellationToken);
}
