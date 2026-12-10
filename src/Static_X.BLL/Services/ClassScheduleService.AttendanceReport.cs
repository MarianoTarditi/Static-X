using System.Globalization;
using BLL.DTOs.Classes;

namespace BLL;

/// <summary>Shapes class attendance reports using the gym's business calendar.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Reports present marks by activity name within the selected Buenos Aires dates.</summary>
    public async Task<ClassAttendanceReportResponse> ReadAttendanceReportAsync(int gymId, string actorId, Guid revision,
        ClassAttendanceReportRequest request, CancellationToken cancellationToken)
    {
        if (!HasDetailScope(gymId, actorId, revision)) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (!DateOnly.TryParseExact(request.From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
            !DateOnly.TryParseExact(request.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to < from || to.DayNumber - from.DayNumber >= 366 || from.DayNumber == 0 || to.DayNumber >= DateOnly.MaxValue.DayNumber - 1)
            throw new ArgumentException("Invalid activity attendance date range.", nameof(request));

        // Pad the SQL window, then apply the exact local calendar filter to aggregate rows across historic offset changes.
        var fromUtc = new DateTimeOffset(from.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtc = new DateTimeOffset(to.AddDays(2).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var rows = await repository.ReadAttendanceReportAsync(gymId, actorId, revision, fromUtc, toUtc, cancellationToken);
        var activities = rows.Where(row =>
            {
                var businessDate = PaymentCoveragePolicy.BusinessDate(row.StartsAt);
                return businessDate >= from && businessDate <= to;
            })
            .GroupBy(row => row.Activity, StringComparer.Ordinal)
            .Select(group => new ClassActivityAttendanceResponse(group.Key, group.Sum(row => row.PresentCount)))
            .OrderByDescending(activity => activity.PresentCount).ThenBy(activity => activity.Activity, StringComparer.Ordinal)
            .ToArray();
        return new ClassAttendanceReportResponse(from, to, activities);
    }
}
