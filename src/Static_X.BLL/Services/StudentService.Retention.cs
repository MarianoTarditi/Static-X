using System.Globalization;
using BLL.DTOs.Students;

namespace BLL;

/// <summary>Reports retention for cohorts at the start of covered, completed periods.</summary>
public sealed partial class StudentService
{
    /// <summary>Compares opening-cohort retention for the selected and directly preceding periods.</summary>
    public async Task<StudentRetentionReportResponse> ReadRetentionAsync(int gymId, string actorId, Guid revision,
        StudentMovementReportRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (!DateOnly.TryParseExact(request.From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
            !DateOnly.TryParseExact(request.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to < from || to.DayNumber - from.DayNumber >= 366 || from.DayNumber <= to.DayNumber - from.DayNumber)
            throw new ArgumentException("Invalid retention date range.", nameof(request));

        var today = PaymentCoveragePolicy.BusinessDate(time.GetUtcNow());
        var startedAt = await repository.ReadMovementCoverageAsync(gymId, actorId, revision, cancellationToken);
        var current = await ReadRetentionPeriodAsync(gymId, actorId, revision, from, to, startedAt, today, cancellationToken);
        var previous = await ReadRetentionPeriodAsync(gymId, actorId, revision, from.AddDays(-(to.DayNumber - from.DayNumber + 1)),
            from.AddDays(-1), startedAt, today, cancellationToken);
        return new StudentRetentionReportResponse(startedAt, current, previous);
    }

    /// <summary>Counts a cohort only if recording covers its opening and the closing day has passed.</summary>
    private async Task<StudentRetentionPeriodResponse> ReadRetentionPeriodAsync(int gymId, string actorId, Guid revision,
        DateOnly from, DateOnly to, DateTimeOffset? startedAt, DateOnly today, CancellationToken cancellationToken)
    {
        if (startedAt is not { } cutoff || to >= today) return new StudentRetentionPeriodResponse(from, to);
        var cutoffDate = PaymentCoveragePolicy.BusinessDate(cutoff);
        if (from < cutoffDate || (from == cutoffDate && cutoff > DateTimeOffset.MinValue &&
            PaymentCoveragePolicy.BusinessDate(cutoff.AddTicks(-1)) == cutoffDate))
            return new StudentRetentionPeriodResponse(from, to);

        var (opening, retained) = await repository.CountRetentionAsync(gymId, actorId, revision, from, to.AddDays(1), cancellationToken);
        return new StudentRetentionPeriodResponse(from, to, opening, retained);
    }
}
