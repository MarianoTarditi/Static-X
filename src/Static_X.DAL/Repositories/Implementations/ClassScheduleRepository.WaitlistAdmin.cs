using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads administrator waitlist pages and assigns only the confirmed eligible head under the gym mutex.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Reads bounded names and an advisory eligible head from one serialized view of the selected gym.</summary>
    public async Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassWaitlistAdminEntryProjection> Items, Guid? NextEligibleEntryId)>
        ReadAdminWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId, int skip, int take,
            Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.GymAdmin, cancellationToken))
            return (ClassDetailReadStatus.Forbidden, [], null);

        var session = await TargetClass(gymId, classId).SingleOrDefaultAsync(cancellationToken);
        if (session is null) return (ClassDetailReadStatus.NotFound, [], null);
        if (session.IsCancelled) return (ClassDetailReadStatus.Found, [], null);

        var now = clock.GetUtcNow().ToUniversalTime();
        var names = from entry in LiveWaitlist(gymId, classId, now)
                    join student in context.Alumnos on new { entry.GymId, Id = entry.StudentId }
                        equals new { student.GymId, student.Id }
                    orderby entry.Sequence
                    select new ClassWaitlistAdminEntryProjection(entry.Id, student.FirstName, student.LastName);
        var items = await names.Skip(skip).Take(take).ToListAsync(cancellationToken);
        var (head, _) = await ReadWaitlistDecisionAsync(gymId, session, businessDate, cancellationToken);
        return (ClassDetailReadStatus.Found, items, head?.Id);
    }

    /// <summary>Rechecks the live actor, capacity, start and eligible head before saving both sides of an assignment.</summary>
    public async Task<ClassWaitlistAssignmentStatus> AssignWaitlistAsync(int gymId, string actorId, Guid membershipRevision,
        Guid classId, Guid expectedEntryId, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.GymAdmin, cancellationToken))
            return ClassWaitlistAssignmentStatus.Forbidden;

        var session = await TargetClass(gymId, classId).SingleOrDefaultAsync(cancellationToken);
        if (session is null) return ClassWaitlistAssignmentStatus.NotFound;
        if (session.IsCancelled) return ClassWaitlistAssignmentStatus.Closed;

        var (head, now) = await ReadWaitlistDecisionAsync(gymId, session, businessDate, cancellationToken);
        var occupied = await ActiveBookings(gymId, classId).CountAsync(cancellationToken) +
            await LiveHolds(gymId, now).CountAsync(h => h.ClassId == classId, cancellationToken);
        if (now >= session.StartsAt) return ClassWaitlistAssignmentStatus.Closed;
        if (head is null || head.Id != expectedEntryId) return ClassWaitlistAssignmentStatus.HeadChanged;
        if (occupied >= session.Capacity) return ClassWaitlistAssignmentStatus.Full;

        StageBooking(gymId, classId, head.StudentId, now);
        head.ClosedAt = now;
        head.ClosureReason = ClassWaitlistClosureReason.ManuallyAssigned;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassWaitlistAssignmentStatus.Assigned;
    }

    /// <summary>Refreshes the clock after the eligibility query and retries if its business date expired during the read.</summary>
    private async Task<(ClassWaitlistEntry? Head, DateTimeOffset Now)> ReadWaitlistDecisionAsync(int gymId, GymClassSession session,
        Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        while (now < session.StartsAt)
        {
            var date = businessDate(now);
            var head = await FirstEligibleWaiterAsync(gymId, session.Id, date, cancellationToken);
            now = clock.GetUtcNow().ToUniversalTime();
            if (now >= session.StartsAt) break;
            if (businessDate(now) == date) return (head, now);
        }
        return (null, now);
    }
}
