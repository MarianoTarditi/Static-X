using Entity;

namespace DAL.Repositories.Interfaces;

public interface IClassScheduleRepository
{
    Task<(ClassScheduleWriteStatus Status, GymClassSession? Session)> WriteAsync(int gymId, string actorId,
        Guid membershipRevision, Guid? id, Guid? expectedRevision, GymClassSession? changes, CancellationToken cancellationToken);
}
