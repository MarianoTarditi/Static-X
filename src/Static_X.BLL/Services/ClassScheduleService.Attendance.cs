using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Validates the assigned trainer's attendance commands and roster page.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Reads the roster with bounded pagination while preserving unmarked attendance.</summary>
    public async Task<(ClassDetailReadStatus Status, ClassAttendancePageResponse? Detail)> ReadAttendanceAsync(
        int gymId, AccountRole role, string actorId, Guid revision, Guid classId, ClassEnrolleePageRequest request,
        CancellationToken cancellationToken)
    {
        if (role != AccountRole.Trainer || !HasDetailScope(gymId, actorId, revision)) return (ClassDetailReadStatus.Forbidden, null);
        ArgumentNullException.ThrowIfNull(request);
        if (classId == Guid.Empty || request.Page is < 1 or > 100_000 || request.PageSize is < 1 or > 100)
            return (ClassDetailReadStatus.Invalid, null);
        var (status, items) = await repository.ReadAttendanceAsync(gymId, actorId, revision, classId,
            (request.Page - 1) * request.PageSize, request.PageSize + 1, cancellationToken);
        return status == ClassDetailReadStatus.Found
            ? (status, new ClassAttendancePageResponse(items.Take(request.PageSize)
                .Select(item => new ClassAttendanceItemResponse(item.StudentId, item.FirstName, item.LastName, item.Present)).ToArray(),
                request.Page, request.PageSize, items.Count > request.PageSize))
            : (status, null);
    }

    /// <summary>Validates an explicit present or absent mark before delegating the locked write.</summary>
    public Task<ClassScheduleWriteStatus> MarkAttendanceAsync(int gymId, AccountRole role, string actorId, Guid revision,
        Guid classId, int studentId, ClassAttendanceRequest request, CancellationToken cancellationToken)
    {
        if (role != AccountRole.Trainer || !HasDetailScope(gymId, actorId, revision))
            return Task.FromResult(ClassScheduleWriteStatus.Forbidden);
        ArgumentNullException.ThrowIfNull(request);
        if (classId == Guid.Empty || studentId <= 0 || request.Present is not { } present)
            throw new ArgumentException("Invalid attendance mark.", nameof(request));
        return repository.MarkAttendanceAsync(gymId, actorId, revision, classId, studentId, present, cancellationToken);
    }
}
