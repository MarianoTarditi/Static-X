using Entity;

namespace DAL.Repositories.Interfaces;

public interface IReceptionRepository
{
    Task<ReceptionHistoryPage> GetHistoryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        int skip, int take, CancellationToken cancellationToken);

    Task<(int StudentId, bool Active, DateOnly? Start, DateOnly? End)?> ReadOwnCoverageAsync(int gymId, string actorId,
        Guid membershipRevision, CancellationToken cancellationToken);

    Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken, ReceptionPassBinding? pass = null);
}
