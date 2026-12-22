using Entity;

namespace DAL.Repositories.Interfaces;

public interface IReceptionRepository
{
    Task<(ReceptionAttempt? Attempt, string? FirstName)> AppendByDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, string lookup,
        Func<bool, DateOnly?, DateOnly?, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken) => throw new UnauthorizedAccessException();

    Task<IReadOnlyList<ReceptionReportDay>> GetReportAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Counts business hours using the supplied calendar selector; an anchor certifies constant whole-hour conversion.</summary>
    Task<IReadOnlyList<ReceptionReportHour>> GetReportHoursAsync(int gymId, string actorId, Guid membershipRevision,
        DateOnly from, DateOnly to, Func<DateTimeOffset, int> businessHour, DateTimeOffset? utcHourAnchor,
        CancellationToken cancellationToken);

    Task<ReceptionSummary> GetSummaryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        CancellationToken cancellationToken);

    Task<ReceptionHistoryPage> GetHistoryAsync(int gymId, string actorId, Guid membershipRevision, DateOnly businessDate,
        int skip, int take, CancellationToken cancellationToken);

    Task<int> ReadWarningDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<int> SetWarningDaysAsync(int gymId, AccountRole role, string actorId, Guid revision, int warningDays, CancellationToken cancellationToken);

    Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken);
}
