using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Restricts automatic reconciliation to configured gyms and supplies the existing coverage calendar.</summary>
public sealed class ClassWaitlistReconciler : IClassWaitlistReconciler
{
    private readonly IClassScheduleRepository repository;
    private readonly ClassWaitlistReconciliationSettings settings;

    /// <summary>Receives scoped persistence and the immutable opt-in allowlist.</summary>
    public ClassWaitlistReconciler(IClassScheduleRepository repository, ClassWaitlistReconciliationSettings settings)
    {
        this.repository = repository;
        this.settings = settings;
    }

    /// <summary>Reads a bounded next candidate only for a configured gym.</summary>
    public Task<Guid?> ReadNextAsync(int gymId, Guid? afterClassId, CancellationToken cancellationToken) =>
        settings.GymIds.Contains(gymId)
            ? repository.ReadNextReconciliationClassAsync(gymId, afterClassId, cancellationToken)
            : Task.FromResult<Guid?>(null);

    /// <summary>Reconciles one exact configured class without granting tenant or platform authority.</summary>
    public Task<int> ReconcileAsync(int gymId, Guid classId, CancellationToken cancellationToken) =>
        settings.GymIds.Contains(gymId) && classId != Guid.Empty
            ? repository.ReconcileWaitlistAsync(gymId, classId, PaymentCoveragePolicy.BusinessDate, cancellationToken)
            : Task.FromResult(0);
}
