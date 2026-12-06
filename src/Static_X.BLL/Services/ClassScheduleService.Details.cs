using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Validates selected personnel scope and maps the requested class detail.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Returns current occupancy without collecting enrollee identities.</summary>
    public async Task<(ClassDetailReadStatus Status, ClassOccupancyResponse? Detail)> ReadOccupancyAsync(
        int gymId, AccountRole role, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        if (!HasDetailScope(gymId, actorId, membershipRevision) || role is not (AccountRole.GymAdmin or AccountRole.Trainer))
            return (ClassDetailReadStatus.Forbidden, null);
        if (classId == Guid.Empty) return (ClassDetailReadStatus.Invalid, null);

        var (status, occupancy) = await repository.ReadOccupancyAsync(gymId, role, actorId, membershipRevision, classId, cancellationToken);
        return (status, occupancy is null ? null : mapper.Map<ClassOccupancyResponse>(occupancy));
    }

    /// <summary>Returns a bounded page of names only for the selected administrator.</summary>
    public async Task<(ClassDetailReadStatus Status, ClassEnrolleePageResponse? Detail)> ReadEnrolleesAsync(
        int gymId, AccountRole role, string actorId, Guid membershipRevision, Guid classId,
        ClassEnrolleePageRequest request, CancellationToken cancellationToken)
    {
        if (!HasDetailScope(gymId, actorId, membershipRevision) || role != AccountRole.GymAdmin)
            return (ClassDetailReadStatus.Forbidden, null);
        ArgumentNullException.ThrowIfNull(request);
        if (classId == Guid.Empty || request.Page is < 1 or > 100_000 || request.PageSize is < 1 or > 100)
            return (ClassDetailReadStatus.Invalid, null);

        var (status, items) = await repository.ReadEnrolleesAsync(gymId, actorId, membershipRevision, classId,
            (request.Page - 1) * request.PageSize, request.PageSize + 1, cancellationToken);
        return status == ClassDetailReadStatus.Found
            ? (status, new ClassEnrolleePageResponse(mapper.Map<ClassEnrolleeResponse[]>(items.Take(request.PageSize)),
                request.Page, request.PageSize, items.Count > request.PageSize))
            : (status, null);
    }

    /// <summary>Checks that the selected gym, actor and revision can identify a live membership.</summary>
    private static bool HasDetailScope(int gymId, string actorId, Guid membershipRevision) =>
        gymId > 0 && !string.IsNullOrWhiteSpace(actorId) && actorId.Length <= 450 && membershipRevision != Guid.Empty;
}
