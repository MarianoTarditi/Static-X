namespace BLL.Services.Interfaces;

public interface IClassWaitlistReconciler
{
    Task<Guid?> ReadNextAsync(int gymId, Guid? afterClassId, CancellationToken cancellationToken);
    Task<int> ReconcileAsync(int gymId, Guid classId, CancellationToken cancellationToken);
}
