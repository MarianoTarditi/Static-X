using BLL.DTOs.Classes;
using Entity;

namespace BLL;

/// <summary>Validates selected Student waitlist scope and maps the caller's own position.</summary>
public sealed partial class ClassScheduleService
{
    /// <summary>Returns the position of the live Student's own active upcoming entry.</summary>
    public async Task<(ClassWaitlistStatus Status, ClassWaitlistPositionResponse? Position)> ReadWaitlistPositionAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        var validation = ValidateWaitlistScope(gymId, actorId, membershipRevision, classId);
        if (validation != ClassWaitlistStatus.Saved) return (validation, null);

        var (status, position) = await repository.ReadWaitlistPositionAsync(gymId, actorId, membershipRevision, classId, cancellationToken);
        return (status, position is null ? null : mapper.Map<ClassWaitlistPositionResponse>(position));
    }

    /// <summary>Joins a full or queue-protected upcoming occurrence with current coverage.</summary>
    public Task<ClassWaitlistStatus> JoinWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, CancellationToken cancellationToken) =>
        WriteWaitlistAsync(gymId, actorId, membershipRevision, classId, leave: false, cancellationToken);

    /// <summary>Closes the caller's own active upcoming entry without requiring current coverage.</summary>
    public Task<ClassWaitlistStatus> LeaveWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, CancellationToken cancellationToken) =>
        WriteWaitlistAsync(gymId, actorId, membershipRevision, classId, leave: true, cancellationToken);

    /// <summary>Checks selected scope before opening the transaction for the requested queue change.</summary>
    private Task<ClassWaitlistStatus> WriteWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, bool leave, CancellationToken cancellationToken)
    {
        var validation = ValidateWaitlistScope(gymId, actorId, membershipRevision, classId);
        return validation == ClassWaitlistStatus.Saved
            ? repository.WriteWaitlistAsync(gymId, actorId, membershipRevision, classId, leave, PaymentCoveragePolicy.BusinessDate, cancellationToken)
            : Task.FromResult(validation);
    }

    /// <summary>Rejects invalid trusted scope or an empty occurrence identifier.</summary>
    private static ClassWaitlistStatus ValidateWaitlistScope(int gymId, string actorId, Guid membershipRevision, Guid classId)
    {
        if (gymId <= 0 || string.IsNullOrWhiteSpace(actorId) || actorId.Length > 450 || membershipRevision == Guid.Empty)
            return ClassWaitlistStatus.Forbidden;
        return classId == Guid.Empty ? ClassWaitlistStatus.Invalid : ClassWaitlistStatus.Saved;
    }
}
