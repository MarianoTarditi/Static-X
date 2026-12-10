using DAL.Repositories.Models;
using Entity;

namespace DAL.Repositories.Interfaces;

public interface IRoutineRepository
{
    Task<RoutineReadResult?> FindForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null);
    Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken);
    Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
        Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null);
}
