using BLL.DTOs.Reception;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates reception authority and decides admission from the persisted ficha and paid coverage.</summary>
public sealed class ReceptionService : IReceptionService
{
    private readonly IReceptionRepository repository;
    private readonly TimeProvider time;

    /// <summary>Receives the transactional repository and the audit clock.</summary>
    public ReceptionService(IReceptionRepository repository, TimeProvider time)
    {
        this.repository = repository;
        this.time = time;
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
        var items = page.Items.Select(item => new ReceptionHistoryItemResponse(item.StudentId, item.StudentName, item.OccurredAt,
            item.ActorId, item.Reason == ReceptionReason.PaidCoverage, item.Reason.ToString())).ToArray();
        return new ReceptionHistoryResponse(today, items, request.Page, request.PageSize, page.TotalCount);
    }

    /// <summary>Records an admitted or denied attempt for an existing ficha in the trusted selected gym.</summary>
    public async Task<ReceptionReceiptResponse?> RecordAsync(int gymId, AccountRole role, string actorId, Guid membershipRevision,
        int studentId, CancellationToken cancellationToken)
    {
        if (gymId <= 0 || role is not (AccountRole.GymAdmin or AccountRole.Trainer) || membershipRevision == Guid.Empty ||
            string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450)
            throw new UnauthorizedAccessException();
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));

        var attempt = await repository.AppendAsync(gymId, role, actorId, membershipRevision, studentId, (active, start, end) =>
        {
            var now = time.GetUtcNow().ToUniversalTime();
            var today = PaymentCoveragePolicy.BusinessDate(now);
            return (Decide(active, start, end, today), now, today);
        }, cancellationToken);
        return attempt is null ? null : new ReceptionReceiptResponse(attempt.Id, attempt.GymId, attempt.StudentId,
            attempt.ActorId, attempt.OccurredAt, attempt.BusinessDate, attempt.Reason == ReceptionReason.PaidCoverage, attempt.Reason.ToString());
    }

    /// <summary>Evaluates physical admission without considering a Student application account.</summary>
    private static ReceptionReason Decide(bool active, DateOnly? start, DateOnly? end, DateOnly today)
    {
        if (!active) return ReceptionReason.InactiveStudent;
        if (start is null || end is null) return ReceptionReason.NoPayment;
        if (!PaymentCoveragePolicy.IsCurrent(PaymentCoveragePolicy.Status(end, today))) return ReceptionReason.CoverageExpired;
        return PaymentCoveragePolicy.HasStarted(start.Value, today) ? ReceptionReason.PaidCoverage : ReceptionReason.CoverageNotStarted;
    }
}
