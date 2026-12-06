using Entity;

namespace DAL.Repositories.Interfaces;

public interface IClassScheduleRepository
{
    Task<(IReadOnlyList<GymClassSession> Items, int TotalCount)> ReadAgendaAsync(int gymId, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        int skip, int take, bool includeCancelled, CancellationToken cancellationToken);

    Task<(ClassScheduleWriteStatus Status, GymClassSession? Session)> WriteAsync(int gymId, string actorId,
        Guid membershipRevision, Guid? id, Guid? expectedRevision, GymClassSession? changes, CancellationToken cancellationToken);
}
