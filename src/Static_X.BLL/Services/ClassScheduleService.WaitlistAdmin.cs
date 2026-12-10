using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Validates administrator queue requests and maps safe waitlist pages.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Returns a bounded FIFO page for the live selected administrator.</summary>
    public async Task<(ClassDetailReadStatus Status, ClassWaitlistAdminPageResponse? Page)> ReadAdminWaitlistAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, ClassWaitlistAdminPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!HasDetailScope(gymId, actorId, membershipRevision)) return (ClassDetailReadStatus.Forbidden, null);
        ArgumentNullException.ThrowIfNull(request);
        if (classId == Guid.Empty || request.Page is < 1 or > 100_000 || request.PageSize is < 1 or > 100)
            return (ClassDetailReadStatus.Invalid, null);

        var (status, items, nextEligibleEntryId) = await repository.ReadAdminWaitlistAsync(gymId, actorId, membershipRevision, classId,
            (request.Page - 1) * request.PageSize, request.PageSize + 1, PaymentCoveragePolicy.BusinessDate, cancellationToken);
        return status == ClassDetailReadStatus.Found
            ? (status, new ClassWaitlistAdminPageResponse(mapper.Map<ClassWaitlistAdminEntryResponse[]>(items.Take(request.PageSize)),
                request.Page, request.PageSize, items.Count > request.PageSize, nextEligibleEntryId))
            : (status, null);
    }

    /// <summary>Passes a valid expected head to the locked assignment without treating it as a target selector.</summary>
    public Task<ClassWaitlistAssignmentStatus> AssignWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        ClassWaitlistAssignmentRequest request, CancellationToken cancellationToken)
    {
        if (!HasDetailScope(gymId, actorId, membershipRevision)) return Task.FromResult(ClassWaitlistAssignmentStatus.Forbidden);
        ArgumentNullException.ThrowIfNull(request);
        return classId == Guid.Empty || request.ExpectedEntryId == Guid.Empty
            ? Task.FromResult(ClassWaitlistAssignmentStatus.Invalid)
            : repository.AssignWaitlistAsync(gymId, actorId, membershipRevision, classId, request.ExpectedEntryId,
                PaymentCoveragePolicy.BusinessDate, cancellationToken);
    }
}
