using System.Globalization;
using BLL.DTOs.Students;

namespace BLL;

/// <summary>Builds a monthly roster movement report from recorded facts.</summary>
public sealed partial class StudentService
{
    /// <summary>Validates the range and fills calendar buckets only where recording coverage exists.</summary>
    public async Task<StudentMovementReportResponse> ReadMovementsAsync(int gymId, string actorId, Guid revision,
        StudentMovementReportRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (!DateOnly.TryParseExact(request.From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
            !DateOnly.TryParseExact(request.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to < from || to.DayNumber - from.DayNumber >= 366)
            throw new ArgumentException("Invalid student movement date range.", nameof(request));

        var (startedAt, counts) = await repository.ReadMovementsAsync(gymId, actorId, revision, from, to, cancellationToken);
        if (startedAt is not { } start) return new StudentMovementReportResponse(from, to, null, []);

        var recordingDate = PaymentCoveragePolicy.BusinessDate(start);
        var first = recordingDate > from ? recordingDate : from;
        var byMonth = counts.ToDictionary(month => (month.Year, month.Month));
        var months = new List<StudentMovementMonthResponse>();
        for (var day = first; day <= to;)
        {
            var endOfMonth = new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month));
            var end = endOfMonth < to ? endOfMonth : to;
            var count = byMonth.GetValueOrDefault((day.Year, day.Month));
            months.Add(new StudentMovementMonthResponse(day, end, count?.Registrations ?? 0,
                count?.Deactivations ?? 0, count?.Reactivations ?? 0));
            if (end == to) break;
            day = end.AddDays(1);
        }
        return new StudentMovementReportResponse(from, to, start, months);
    }

    /// <summary>Validates a selected monthly bucket and maps one page of actual roster movements.</summary>
    public async Task<StudentMovementDetailPageResponse> ReadMovementDetailsAsync(int gymId, string actorId, Guid revision,
        StudentMovementDetailRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || !IsAssignmentIdentifier(actorId) || revision == Guid.Empty) throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        if (!DateOnly.TryParseExact(request.From, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
            !DateOnly.TryParseExact(request.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
            to < from || from.Year != to.Year || from.Month != to.Month ||
            request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new ArgumentException("Invalid student movement detail range or page.", nameof(request));

        var (items, total) = await repository.ReadMovementDetailsAsync(gymId, actorId, revision, from, to,
            (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken);
        return new StudentMovementDetailPageResponse(request.Page, request.PageSize, total, items.Select(row =>
            new StudentMovementDetailResponse(row.StudentId, $"{row.FirstName} {row.LastName}", row.Date, row.Kind)).ToArray());
    }
}
