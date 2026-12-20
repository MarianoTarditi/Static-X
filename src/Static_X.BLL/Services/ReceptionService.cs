using System.Globalization;
using BLL.DTOs.Reception;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates reception authority and decides admission from the persisted ficha and paid coverage.</summary>
public sealed partial class ReceptionService : IReceptionService
{
    private readonly IReceptionRepository repository;
    private readonly TimeProvider time;
    private readonly IReceptionPassProtector passes;
    private readonly StudentDniLookup? dniLookup;

    /// <summary>Receives the transactional repository, audit clock and pass protector.</summary>
    public ReceptionService(IReceptionRepository repository, TimeProvider time, IReceptionPassProtector passes, StudentDniLookup? dniLookup = null)
    {
        this.repository = repository;
        this.time = time;
        this.passes = passes;
        this.dniLookup = dniLookup;
    }

    /// <summary>Validates the report range and maps daily, hourly and preceding-period admission counts.</summary>
    public async Task<ReceptionReportResponse> GetReportAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionReportRequest request, CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || role != AccountRole.GymAdmin)
            throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (!DateOnly.TryParseExact(request.From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
            !DateOnly.TryParseExact(request.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to.DayNumber < from.DayNumber || to.DayNumber - from.DayNumber >= 366 ||
            from.DayNumber < to.DayNumber - from.DayNumber + 1)
            throw new ArgumentException("Invalid reception report date range.", nameof(request));

        var duration = to.DayNumber - from.DayNumber + 1;
        var previousFrom = from.AddDays(-duration);
        var previousTo = from.AddDays(-1);
        var counts = await repository.GetReportAsync(gymId, actorId, membershipRevision, from, to, cancellationToken);
        var byDate = counts.ToDictionary(day => day.BusinessDate, day => day.AdmittedVisits);
        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1)
            .Select(offset => from.AddDays(offset))
            .Select(date => new ReceptionReportDayResponse(date, byDate.GetValueOrDefault(date)))
            .ToArray();
        var previous = await repository.GetReportAsync(gymId, actorId, membershipRevision, previousFrom, previousTo, cancellationToken);
        var hourly = await repository.GetReportHoursAsync(gymId, actorId, membershipRevision, from, to,
            PaymentCoveragePolicy.BusinessHour, PaymentCoveragePolicy.ReportUtcHourAnchor(from, to), cancellationToken);
        var byHour = hourly.GroupBy(row => row.Hour).ToDictionary(group => group.Key, group => group.Sum(row => row.AdmittedVisits));
        var hours = Enumerable.Range(0, 24)
            .Select(hour => new ReceptionReportHourResponse(hour, byHour.GetValueOrDefault(hour))).ToArray();
        var datesByWeekday = days.GroupBy(day => day.BusinessDate.DayOfWeek).ToDictionary(group => group.Key, group => group.Count());
        var weekdayHours = hourly.Select(row => new ReceptionReportWeekdayHourResponse(
                row.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)row.DayOfWeek, row.Hour, row.AdmittedVisits,
                datesByWeekday.GetValueOrDefault(row.DayOfWeek)))
            .OrderBy(row => row.IsoWeekday).ThenBy(row => row.Hour).ToArray();
        var total = days.Sum(day => (long)day.AdmittedVisits);
        var previousTotal = previous.Sum(day => (long)day.AdmittedVisits);
        return new ReceptionReportResponse(from, to, total, days, previousFrom, previousTo, previousTotal,
            total - previousTotal, hours, weekdayHours);
    }

    /// <summary>Validates staff scope and sets the Buenos Aires business-day bounds for payment attribution.</summary>
    public Task<ReceptionPaymentLinkStatus> LinkPaymentAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        long attemptId, long paymentId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, membershipRevision);
        if (attemptId <= 0) throw new ArgumentOutOfRangeException(nameof(attemptId));
        if (paymentId <= 0) throw new ArgumentOutOfRangeException(nameof(paymentId));

        var now = time.GetUtcNow().ToUniversalTime();
        var today = PaymentCoveragePolicy.BusinessDate(now);
        return repository.LinkPaymentAsync(gymId, role, actorId, membershipRevision, attemptId, paymentId, today,
            PaymentCoveragePolicy.BusinessDayStartUtc(today), PaymentCoveragePolicy.BusinessDayStartUtc(today.AddDays(1)), now, cancellationToken);
    }

    /// <summary>Maps the authorized gym's decision counts and linked collections for the current business day.</summary>
    public async Task<ReceptionSummaryResponse> GetSummaryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || role != AccountRole.GymAdmin)
            throw new UnauthorizedAccessException();

        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var summary = await repository.GetSummaryAsync(gymId, actorId, membershipRevision, today, cancellationToken);
        return new ReceptionSummaryResponse(today, summary.TotalAttempts, summary.AdmittedAttempts,
            summary.CoverageExpiredDenials, summary.InactiveStudentDenials, summary.NoPaymentDenials, summary.CoverageNotStartedDenials,
            summary.DoorCollectedCents, summary.CurrentOccupancy);
    }

    /// <summary>Validates the selected administrator and maps the current Buenos Aires day's persisted decisions.</summary>
    public async Task<ReceptionHistoryResponse> GetHistoryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionHistoryRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role != AccountRole.GymAdmin || membershipRevision == Guid.Empty ||
            string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450)
            throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || offset > int.MaxValue)
            throw new ArgumentException("Invalid reception history page.", nameof(request));

        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var page = await repository.GetHistoryAsync(gymId, actorId, membershipRevision, today, (int)offset, request.PageSize, cancellationToken);
        var items = page.Items.Select(item => new ReceptionHistoryItemResponse(item.Id, item.StudentId, item.StudentName, item.OccurredAt,
            item.ActorId, IsAdmitted(item.Reason), item.Reason.ToString(), item.LinkedPaymentId)).ToArray();
        return new ReceptionHistoryResponse(today, items, request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Records an admitted or denied attempt for an existing ficha in the trusted selected gym.</summary>
    public async Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, membershipRevision);
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));

        return await AppendAsync(gymId, role, actorId, membershipRevision, studentId, null, cancellationToken);
    }

    /// <summary>Records a DNI admission attempt and returns the reason code, a Spanish message and the first name only on admission.</summary>
    public async Task<ReceptionDniResponse> RecordDniAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision, ReceptionDniRequest request,
        CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, membershipRevision);
        ArgumentNullException.ThrowIfNull(request);
        if (dniLookup is not { IsConfigured: true }) throw new StudentDniUnavailableException();
        var lookup = dniLookup.Compute(gymId, request.Dni);
        if (lookup is null) return new ReceptionDniResponse(false, "InvalidDni", "DNI inválido");
        // An unknown DNI is not recorded: attempts reference a ficha and the plain DNI is never persisted.
        var (attempt, firstName) = await repository.AppendByDniAsync(gymId, role, actorId, membershipRevision, lookup,
            (active, start, end, _, warningDays) => DecideAtReception(active, start, end, warningDays, null), cancellationToken);
        if (attempt is null) return new ReceptionDniResponse(false, "DniNotFound", "DNI no encontrado");
        var admitted = IsAdmitted(attempt.Reason);
        return new ReceptionDniResponse(admitted, attempt.Reason.ToString(), DniMessage(attempt.Reason), admitted ? firstName : null);
    }

    /// <summary>Maps a persisted reception reason to the Spanish message shown at the desk.</summary>
    private static string DniMessage(ReceptionReason reason) => reason switch
    {
        ReceptionReason.InactiveStudent => "Ficha inactiva",
        ReceptionReason.NoPayment => "Sin pagos registrados",
        ReceptionReason.CoverageExpired => "Cuota vencida",
        ReceptionReason.CoverageNotStarted => "La cuota todavía no empezó",
        ReceptionReason.CoverageExpiringSoon => "Cuota por vencer",
        ReceptionReason.PaidCoverage => "Ingreso registrado",
        _ => IsAdmitted(reason) ? "Ingreso registrado" : "Consultá en recepción"
    };

    /// <summary>Issues a short-lived pass only for the selected Student's active and covered ficha.</summary>
    public async Task<ReceptionPassResponse?> IssuePassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || role != AccountRole.Student)
            throw new UnauthorizedAccessException();

        var snapshot = await repository.ReadOwnCoverageAsync(gymId, actorId, membershipRevision, cancellationToken);
        if (snapshot is not { } student) return null;

        var now = time.GetUtcNow().ToUniversalTime();
        if (Decide(student.Active, student.Start, student.End, PaymentCoveragePolicy.BusinessDate(now)) != ReceptionReason.PaidCoverage)
            return null;

        var payload = new ReceptionPassPayload(Guid.NewGuid(), gymId, student.StudentId, actorId, membershipRevision, now.AddSeconds(30));
        return new ReceptionPassResponse(passes.Protect(payload), payload.ExpiresAt);
    }

    /// <summary>Validates the protected same-gym binding before attempting a locked redemption.</summary>
    public async Task<ReceptionReceiptResponse?> RedeemPassAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        ReceptionPassRequest request, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, membershipRevision);
        ArgumentNullException.ThrowIfNull(request);

        var pass = passes.Unprotect(request.Pass);
        if (pass is null || pass.Id == Guid.Empty || pass.StudentId <= 0 || pass.GymId != gymId ||
            !ValidScope(pass.GymId, pass.AccountId, pass.MembershipRevision) || time.GetUtcNow() >= pass.ExpiresAt)
            return null;

        return await AppendAsync(gymId, role, actorId, membershipRevision, pass.StudentId, pass, cancellationToken);
    }

    /// <summary>Decides from the locked snapshot, rechecking expiry at the same clock reading used for the audit.</summary>
    private async Task<ReceptionReceiptResponse?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, ReceptionPassPayload? pass, CancellationToken cancellationToken)
    {
        var binding = pass is null ? null : new ReceptionPassBinding(pass.Id, pass.GymId, pass.StudentId, pass.AccountId, pass.MembershipRevision);
        var attempt = await repository.AppendAsync(gymId, role, actorId, membershipRevision, studentId,
            (active, start, end, _, warningDays) => DecideAtReception(active, start, end, warningDays, pass?.ExpiresAt), cancellationToken, binding);
        return attempt is null ? null : new ReceptionReceiptResponse(attempt.Id, attempt.GymId, attempt.StudentId,
            attempt.ActorId, attempt.OccurredAt, attempt.BusinessDate, IsAdmitted(attempt.Reason), attempt.Reason.ToString());
    }

    /// <summary>Applies the same clock and coverage policy to every reception entry method.</summary>
    private (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)? DecideAtReception(bool active,
        DateOnly? start, DateOnly? end, int warningDays, DateTimeOffset? passExpiresAt)
    {
        var now = time.GetUtcNow().ToUniversalTime();
        if (passExpiresAt is { } expires && now >= expires) return null;
        var today = PaymentCoveragePolicy.BusinessDate(now);
        var reason = Decide(active, start, end, today);
        if (reason == ReceptionReason.PaidCoverage && end is { } coverageEnd && coverageEnd.DayNumber - today.DayNumber <= warningDays)
            reason = ReceptionReason.CoverageExpiringSoon;
        return (reason, now, today);
    }

    /// <summary>Rejects missing or untrusted selected staff authority.</summary>
    private static void ValidateStaff(int gymId, AccountRole role, string actorId, Guid membershipRevision)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || role is not (AccountRole.GymAdmin or AccountRole.Trainer))
            throw new UnauthorizedAccessException();
    }

    /// <summary>Checks the shape of the selected membership's trusted identifiers.</summary>
    private static bool ValidScope(int gymId, string actorId, Guid membershipRevision) =>
        gymId > 0 && membershipRevision != Guid.Empty && !string.IsNullOrWhiteSpace(actorId) && actorId.Length <= 450;

    /// <summary>Evaluates physical admission without considering a Student application account.</summary>
    private static ReceptionReason Decide(bool active, DateOnly? start, DateOnly? end, DateOnly today)
    {
        if (!active) return ReceptionReason.InactiveStudent;
        if (start is null || end is null) return ReceptionReason.NoPayment;
        if (today >= end.Value) return ReceptionReason.CoverageExpired;
        return PaymentCoveragePolicy.HasStarted(start.Value, today) ? ReceptionReason.PaidCoverage : ReceptionReason.CoverageNotStarted;
    }

    /// <summary>Identifies all persisted admission outcomes.</summary>
    private static bool IsAdmitted(ReceptionReason reason) => reason is ReceptionReason.PaidCoverage or ReceptionReason.GracePeriod or
        ReceptionReason.CoverageExpiringSoon or ReceptionReason.AuthorizedException or ReceptionReason.DayPass;

    /// <summary>Rejects the retired administrator exception without recording an admission.</summary>
    public Task<ReceptionReceiptResponse?> RecordExceptionAsync(int gymId, string actorId, Guid revision, int studentId,
        CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<ReceptionReceiptResponse?>(null);
    }

    /// <summary>Reads expiry warnings and reports that admission grace is disabled.</summary>
    public async Task<ReceptionGraceSettingsResponse> ReadGraceDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        var (_, warningDays) = await repository.ReadGraceDaysAsync(gymId, actorId, revision, cancellationToken);
        return new ReceptionGraceSettingsResponse(0, warningDays);
    }

    /// <summary>Updates expiry warnings while rejecting any attempt to enable admission grace.</summary>
    public async Task<ReceptionGraceSettingsResponse> SetGraceDaysAsync(int gymId, string actorId, Guid revision,
        ReceptionGraceSettingsRequest request, CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.GraceDays != 0 || request.WarningDays is < 0 or > 3)
            throw new ArgumentException("Invalid reception settings.", nameof(request));
        var (graceDays, warningDays) = await repository.SetGraceDaysAsync(gymId, actorId, revision,
            0, request.WarningDays, cancellationToken);
        return new ReceptionGraceSettingsResponse(graceDays, warningDays);
    }
}
