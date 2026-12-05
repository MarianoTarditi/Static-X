using Entity;

namespace DAL.Repositories.Interfaces;

public interface IReceptionRepository
{
    Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)> decide,
        CancellationToken cancellationToken);
}
