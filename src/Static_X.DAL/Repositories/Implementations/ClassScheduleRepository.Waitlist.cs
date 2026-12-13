using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads own waitlist positions and serializes Student queue changes with gym writers.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Counts active FIFO entries through the caller's own entry without returning anyone's identity.</summary>
    public async Task<(ClassWaitlistStatus Status, ClassWaitlistPositionProjection? Position)> ReadWaitlistPositionAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var active = LiveWaitlist(gymId, classId, now);
        var ownPosition =
            from entry in active
            join student in context.Alumnos on new { entry.GymId, Id = entry.StudentId } equals new { student.GymId, student.Id }
            where student.IsActive && student.AccountId == actorId &&
                context.GymClassSessions.Any(s => s.GymId == gymId && s.Id == classId && !s.IsCancelled && s.StartsAt > now)
            select (long?)active.LongCount(other => other.Sequence <= entry.Sequence);
        var result = await EligibleMembership(gymId, actorId, AccountRole.Student)
            .Where(m => m.Revision == membershipRevision && context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled))
            .Select(m => new { Position = ownPosition.FirstOrDefault() })
            .SingleOrDefaultAsync(cancellationToken);
        if (result is null) return (ClassWaitlistStatus.Forbidden, null);

        return result.Position is { } position
            ? (ClassWaitlistStatus.Saved, new ClassWaitlistPositionProjection(position))
            : (ClassWaitlistStatus.EntryNotFound, null);
    }

    /// <summary>Applies a Student join or leave against fresh facts under the existing tenant mutex.</summary>
    public async Task<ClassWaitlistStatus> WriteWaitlistAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        bool leave, Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.Student, cancellationToken))
            return ClassWaitlistStatus.Forbidden;

        var studentId = await context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId && s.IsActive)
            .Select(s => (int?)s.Id).SingleOrDefaultAsync(cancellationToken);
        if (studentId is not { } fichaId)
            return leave ? ClassWaitlistStatus.EntryNotFound : ClassWaitlistStatus.CoverageRequired;

        var session = await context.GymClassSessions.AsNoTracking()
            .SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == classId, cancellationToken);
        if (session is null)
            return leave ? ClassWaitlistStatus.EntryNotFound : ClassWaitlistStatus.ClassNotFound;

        var entries = ActiveWaitlist(gymId, classId);
        var own = await entries.SingleOrDefaultAsync(e => e.StudentId == fichaId, cancellationToken);
        var now = clock.GetUtcNow().ToUniversalTime();
        var hold = own is null ? null : await context.ClassWaitlistHolds.SingleOrDefaultAsync(h =>
            h.GymId == gymId && h.EntryId == own.Id && h.ClosedAt == null, cancellationToken);
        if (own is not null && hold is not null && now >= hold.ExpiresAt)
        {
            CloseOffer(hold, own, now, ClassWaitlistHoldClosureReason.Expired);
            await context.SaveChangesAsync(cancellationToken);
            own = null;
            if (leave)
            {
                await transaction.CommitAsync(cancellationToken);
                return ClassWaitlistStatus.EntryNotFound;
            }
        }
        if (leave)
        {
            if (own is null || session.IsCancelled) return ClassWaitlistStatus.EntryNotFound;
            if (now >= session.StartsAt) return ClassWaitlistStatus.Closed;
            if (hold is not null) CloseOffer(hold, own, now, ClassWaitlistHoldClosureReason.Declined);
            else
            {
                own.ClosedAt = now;
                own.ClosureReason = ClassWaitlistClosureReason.VoluntaryLeave;
            }
        }
        else
        {
            var today = businessDate(now);
            if (!await CoveredStudents(gymId, today).AnyAsync(s => s.Id == fichaId, cancellationToken))
                return ClassWaitlistStatus.CoverageRequired;
            if (session.IsCancelled || now >= session.StartsAt) return ClassWaitlistStatus.Closed;
            var bookings = ActiveBookings(gymId, classId);
            if (await bookings.AnyAsync(b => b.StudentId == fichaId, cancellationToken))
                return ClassWaitlistStatus.AlreadyBooked;
            if (own is not null) return ClassWaitlistStatus.Saved;
            if (await bookings.CountAsync(cancellationToken) +
                await LiveHolds(gymId, now).CountAsync(h => h.ClassId == classId, cancellationToken) < session.Capacity &&
                await FirstEligibleWaiterAsync(gymId, session, today, cancellationToken) is null)
                return ClassWaitlistStatus.SeatAvailable;

            var lastSequence = await context.ClassWaitlistEntries.Where(e => e.GymId == gymId && e.ClassId == classId)
                .MaxAsync(e => (long?)e.Sequence, cancellationToken);
            context.ClassWaitlistEntries.Add(new ClassWaitlistEntry
            {
                Id = Guid.NewGuid(), GymId = gymId, ClassId = classId, StudentId = fichaId,
                Sequence = checked((lastSequence ?? 0) + 1), EnqueuedAt = now
            });
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassWaitlistStatus.Saved;
    }

    /// <summary>Finds the first eligible never-offered entry under the gym lock without consuming ineligible entries.</summary>
    private Task<ClassWaitlistEntry?> FirstEligibleWaiterAsync(int gymId, GymClassSession session, DateOnly today,
        CancellationToken cancellationToken) => EligibleWaiters(gymId, session, today).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Orders never-offered, covered, explicitly linked Student candidates without consuming ineligible entries.</summary>
    private IQueryable<ClassWaitlistEntry> EligibleWaiters(int gymId, GymClassSession session, DateOnly today)
    {
        var classId = session.Id;
        var memberships = EligibleMembership(gymId, AccountRole.Student);
        var bookings = ActiveBookings(gymId, classId);
        var atLimit = StudentsAtWeeklyLimit(gymId, session.StartsAt);
        return (from entry in ActiveWaitlist(gymId, classId)
                join student in CoveredStudents(gymId, today) on entry.StudentId equals student.Id
                where memberships.Any(m => m.AccountId == student.AccountId) &&
                    !atLimit.Contains(student.Id) &&
                    !bookings.Any(b => b.StudentId == entry.StudentId) &&
                    !context.ClassWaitlistHolds.Any(h => h.GymId == gymId && h.EntryId == entry.Id)
                orderby entry.Sequence
                select entry);
    }

    /// <summary>Filters active same-gym fichas on the latest nonvoid payment's half-open coverage period.</summary>
    private IQueryable<Student> CoveredStudents(int gymId, DateOnly today) =>
        from student in context.Alumnos
        where student.GymId == gymId && student.IsActive &&
            context.Payments.Any(p => p.GymId == gymId && p.StudentId == student.Id && p.VoidedAt == null &&
                p.CoverageStart <= today && today < p.CoverageEndExclusive &&
                !context.Payments.Any(later => later.GymId == p.GymId && later.StudentId == p.StudentId &&
                    later.VoidedAt == null && later.Sequence > p.Sequence))
        select student;

    /// <summary>Scopes active entries to exactly one occurrence in the selected gym.</summary>
    private IQueryable<ClassWaitlistEntry> ActiveWaitlist(int gymId, Guid classId) =>
        context.ClassWaitlistEntries.Where(e => e.GymId == gymId && e.ClassId == classId && e.ClosedAt == null);
}
