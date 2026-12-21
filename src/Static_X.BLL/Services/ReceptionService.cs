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
    private readonly StudentDniLookup? dniLookup;

    /// <summary>Receives the transactional repository, audit clock and DNI lookup.</summary>
    public ReceptionService(IReceptionRepository repository, TimeProvider time, StudentDniLookup? dniLookup = null)
    {
        this.repository = repository;
        this.time = time;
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

    /// <summary>Maps the authorized gym's decision counts for the current business day.</summary>
    public async Task<ReceptionSummaryResponse> GetSummaryAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || role != AccountRole.GymAdmin)
            throw new UnauthorizedAccessException();

        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var summary = await repository.GetSummaryAsync(gymId, actorId, membershipRevision, today, cancellationToken);
        return new ReceptionSummaryResponse(today, summary.TotalAttempts, summary.AdmittedAttempts,
            summary.CoverageExpiredDenials, summary.InactiveStudentDenials, summary.NoPaymentDenials, summary.CoverageNotStartedDenials);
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
            item.ActorId, IsAdmitted(item.Reason), item.Reason.ToString())).ToArray();
        return new ReceptionHistoryResponse(today, items, request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Records an admitted or denied attempt for an existing ficha in the trusted selected gym.</summary>
    public async Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, role, actorId, membershipRevision);
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));

        return await AppendAsync(gymId, role, actorId, membershipRevision, studentId, cancellationToken);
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
            (active, start, end, warningDays) => DecideAtReception(active, start, end, warningDays), cancellationToken);
        if (attempt is null) return new ReceptionDniResponse(false, "DniNotFound", "DNI no encontrado");
        var admitted = IsAdmitted(attempt.Reason);
        return new ReceptionDniResponse(admitted, attempt.Reason.ToString(), DniMessage(attempt.Reason), admitted ? firstName : null);
    }

    /// <summary>Maps a persisted reception reason to the Spanish message shown at the desk.</summary>
    private static string DniMessage(ReceptionReason reason) => reason switch
    {
        var item when item == ReceptionReason.InactiveStudent => "Ficha inactiva",
        var item when item == ReceptionReason.NoPayment => "Sin pagos registrados",
        var item when item == ReceptionReason.CoverageExpired => "Cuota vencida",
        var item when item == ReceptionReason.CoverageNotStarted => "La cuota todavía no empezó",
        var item when item == ReceptionReason.CoverageExpiringSoon => "Cuota por vencer",
        var item when item == ReceptionReason.PaidCoverage => "Ingreso registrado",
        _ => IsAdmitted(reason) ? "Ingreso registrado" : "Consultá en recepción"
    };

    /// <summary>Decides from the locked snapshot and maps the persisted attempt to a receipt.</summary>
    private async Task<ReceptionReceiptResponse?> AppendAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken)
    {
        var attempt = await repository.AppendAsync(gymId, role, actorId, membershipRevision, studentId,
            (active, start, end, warningDays) => DecideAtReception(active, start, end, warningDays), cancellationToken);
        return attempt is null ? null : new ReceptionReceiptResponse(attempt.Id, attempt.GymId, attempt.StudentId,
            attempt.ActorId, attempt.OccurredAt, attempt.BusinessDate, IsAdmitted(attempt.Reason), attempt.Reason.ToString());
    }

    /// <summary>Applies the same clock and coverage policy to every reception entry method.</summary>
    private (ReceptionReason Reason, DateTimeOffset OccurredAt, DateOnly BusinessDate)? DecideAtReception(bool active,
        DateOnly? start, DateOnly? end, int warningDays)
    {
        var now = time.GetUtcNow().ToUniversalTime();
        var today = PaymentCoveragePolicy.BusinessDate(now);
        var reason = Decide(active, start, end, today);
        if (reason == ReceptionReason.PaidCoverage && end is { } coverageEnd && coverageEnd.DayNumber - today.DayNumber <= warningDays)
            reason = ReceptionReason.CoverageExpiringSoon;
        return (reason, now, today);
    }

    /// <summary>Rejects missing or untrusted selected staff authority.</summary>
    private static void ValidateStaff(int gymId, AccountRole role, string actorId, Guid membershipRevision)
    {
        if (!ValidScope(gymId, actorId, membershipRevision) || !(role == AccountRole.GymAdmin || role == AccountRole.Trainer))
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
    private static bool IsAdmitted(ReceptionReason reason) => (reason == ReceptionReason.PaidCoverage || reason == ReceptionReason.CoverageExpiringSoon);

    /// <summary>Reads the expiry warning window for the selected administrator's gym.</summary>
    public async Task<ReceptionWarningSettingsResponse> ReadWarningDaysAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        return new ReceptionWarningSettingsResponse(await repository.ReadWarningDaysAsync(gymId, actorId, revision, cancellationToken));
    }

    /// <summary>Validates and updates the expiry warning window between zero and three days.</summary>
    public async Task<ReceptionWarningSettingsResponse> SetWarningDaysAsync(int gymId, string actorId, Guid revision,
        ReceptionWarningSettingsRequest request, CancellationToken cancellationToken)
    {
        if (!ValidScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (request.WarningDays is not { } days || days is < 0 or > 3)
            throw new ArgumentException("Invalid reception settings.", nameof(request));
        return new ReceptionWarningSettingsResponse(await repository.SetWarningDaysAsync(gymId, actorId, revision, days, cancellationToken));
    }
}
