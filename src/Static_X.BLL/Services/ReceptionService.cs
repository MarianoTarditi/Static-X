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
    private readonly IReceptionPassProtector passes;

    /// <summary>Receives the transactional repository, audit clock and pass protector.</summary>
    public ReceptionService(IReceptionRepository repository, TimeProvider time, IReceptionPassProtector passes)
    {
        this.repository = repository;
        this.time = time;
        this.passes = passes;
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
        ValidateStaff(gymId, role, actorId, membershipRevision);
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));

        return await AppendAsync(gymId, role, actorId, membershipRevision, studentId, null, cancellationToken);
    }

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
        var attempt = await repository.AppendAsync(gymId, role, actorId, membershipRevision, studentId, (active, start, end) =>
        {
            var now = time.GetUtcNow().ToUniversalTime();
            if (pass is not null && now >= pass.ExpiresAt) return null;
            var today = PaymentCoveragePolicy.BusinessDate(now);
            return (Decide(active, start, end, today), now, today);
        }, cancellationToken, binding);
        return attempt is null ? null : new ReceptionReceiptResponse(attempt.Id, attempt.GymId, attempt.StudentId,
            attempt.ActorId, attempt.OccurredAt, attempt.BusinessDate, attempt.Reason == ReceptionReason.PaidCoverage, attempt.Reason.ToString());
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
        if (!PaymentCoveragePolicy.IsCurrent(PaymentCoveragePolicy.Status(end, today))) return ReceptionReason.CoverageExpired;
        return PaymentCoveragePolicy.HasStarted(start.Value, today) ? ReceptionReason.PaidCoverage : ReceptionReason.CoverageNotStarted;
    }
}
