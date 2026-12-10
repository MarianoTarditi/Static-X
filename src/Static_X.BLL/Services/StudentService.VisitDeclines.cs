using BLL.DTOs.Students;

namespace BLL;

/// <summary>Applies the roster follow-up policy to completed business weeks.</summary>
public sealed partial class StudentService
{
    /// <summary>Validates selected administrator scope and describes observed visit declines.</summary>
    public async Task<StudentVisitDeclinePageResponse> ReadVisitDeclinesAsync(int gymId, string actorId, Guid revision,
        StudentVisitDeclineRequest request, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || revision == Guid.Empty)
            throw new UnauthorizedAccessException();
        ArgumentNullException.ThrowIfNull(request);
        var offset = ((long)request.Page - 1) * request.PageSize;
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || offset > int.MaxValue)
            throw new ArgumentException("Invalid follow-up pagination.", nameof(request));

        var today = GetBusinessDate(time.GetUtcNow());
        var (rows, total) = await repository.ReadVisitDeclinesAsync(gymId, actorId, revision, today,
            minimumBaseline: 2, minimumDeclinePercent: 50, skip: (int)offset, take: request.PageSize, cancellationToken: cancellationToken);
        var items = rows.Select(row =>
        {
            var high = row.Week3 + row.Week4 == 0;
            return new StudentVisitDeclineResponse(row.StudentId, row.FirstName + " " + row.LastName, row.LastVisitDate,
                [row.Week1, row.Week2, row.Week3, row.Week4], PaymentCoveragePolicy.Status(row.CoverageEndExclusive, today),
                row.CoverageEndExclusive, high ? "high" : "medium", high
                    ? "No registró ingresos en los últimos 14 días completos."
                    : "Sus ingresos bajaron al menos un 50 % respecto de los 14 días anteriores.");
        }).ToArray();
        return new StudentVisitDeclinePageResponse(today.AddDays(-28), today.AddDays(-1), request.Page, request.PageSize, total, items);
    }
}
