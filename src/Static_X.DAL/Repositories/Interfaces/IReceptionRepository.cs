using Entity;

namespace DAL.Repositories.Interfaces;

public interface IReceptionRepository
{
    Task<(ReceptionAttempt? Attempt, string? FirstName)> AppendByDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, string lookup,
        Func<bool, DateOnly?, DateOnly?, int, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken) => throw new UnauthorizedAccessException();
    Task<long> GetDayPassPriceAsync(int gymId, AccountRole role, string actorId, Guid revision, CancellationToken ct);
    Task<ReceptionDayPass?> ReadDayPassAsync(int gymId, AccountRole role, string actorId, Guid revision, long id, CancellationToken ct);

    Task<ReceptionOfflineRecord?> ReceiveOfflineAsync(AccountRole role, Guid revision, ReceptionOfflineRecord record, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceptionOfflineRecord>> ListPendingOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long afterId, CancellationToken cancellationToken);
    Task<ReceptionOfflineRecord?> ReviewOfflineAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long id, string disposition, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<ReceptionOccupant>> ListOccupantsAsync(int gymId, AccountRole role, string actorId, Guid revision,
        int afterStudentId, int limit, CancellationToken cancellationToken);
    Task<bool> RecordExitAsync(int gymId, AccountRole role, string actorId, Guid revision, long visitId, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task RegisterDeviceAsync(string actorId, Guid revision, ReceptionDevice device, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceptionDevice>> ReadDevicesAsync(int gymId, string actorId, Guid revision, Guid? deviceId,
        int offset, int limit, CancellationToken cancellationToken);
    Task<bool> RevokeDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<bool> RecordDeviceContactAsync(Guid deviceId, byte[] credentialHash, DateTimeOffset now, CancellationToken cancellationToken);

    Task<ReceptionPaymentLinkStatus> LinkPaymentAsync(int gymId, AccountRole role, string actorId, Guid revision,
        long attemptId, long paymentId, DateOnly businessDate, DateTimeOffset fromUtc, DateTimeOffset toUtc,
        DateTimeOffset linkedAt, CancellationToken cancellationToken);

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

    Task<(int GraceDays, int WarningDays)> ReadGraceDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken);
    Task<(int GraceDays, int WarningDays)> SetGraceDaysAsync(int gymId, string actorId, Guid revision, int graceDays, int? warningDays, CancellationToken cancellationToken);

    Task<(int StudentId, bool Active, DateOnly? Start, DateOnly? End, int GraceDays)?> ReadOwnCoverageAsync(int gymId, string actorId,
        Guid membershipRevision, CancellationToken cancellationToken);

    Task<ReceptionAttempt?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, int studentId,
        Func<bool, DateOnly?, DateOnly?, int, int, (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)?> decide,
        CancellationToken cancellationToken, ReceptionPassBinding? pass = null);
}
