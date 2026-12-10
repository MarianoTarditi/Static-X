using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads and records attendance for an occurrence's assigned trainer.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Pages booked students and their marks behind the live trainer and assignment predicates.</summary>
    public async Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassAttendanceProjection> Items)> ReadAttendanceAsync(
        int gymId, string actorId, Guid revision, Guid classId, int skip, int take, CancellationToken cancellationToken)
    {
        var authority = AuthorizedDetailGyms(gymId, actorId, revision, AccountRole.Trainer);
        var targets = TargetClass(gymId, classId).Where(c => c.TrainerAccountId == actorId && !c.IsCancelled);
        var assigned = await authority.Select(g => (bool?)targets.Any()).SingleOrDefaultAsync(cancellationToken);
        if (assigned is null) return (ClassDetailReadStatus.Forbidden, []);
        if (!assigned.Value) return (ClassDetailReadStatus.NotFound, []);

        var roster = from booking in ActiveBookings(gymId, classId)
                     join student in context.Alumnos on new { booking.GymId, booking.StudentId }
                         equals new { student.GymId, StudentId = student.Id }
                     where authority.Any() && targets.Any()
                     orderby booking.StudentId
                     select new ClassAttendanceProjection(booking.StudentId, student.FirstName, student.LastName,
                         context.ClassAttendances.Where(mark => mark.GymId == booking.GymId &&
                             mark.ClassId == booking.ClassId && mark.StudentId == booking.StudentId)
                             .Select(mark => (bool?)mark.Present).FirstOrDefault());
        return (ClassDetailReadStatus.Found, await roster.Skip(skip).Take(take).ToArrayAsync(cancellationToken));
    }

    /// <summary>Upserts a mark after rechecking live assignment, class start and enrollment under the tenant mutex.</summary>
    public async Task<ClassScheduleWriteStatus> MarkAttendanceAsync(int gymId, string actorId, Guid revision, Guid classId,
        int studentId, bool present, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, revision, AccountRole.Trainer, cancellationToken))
            return ClassScheduleWriteStatus.Forbidden;

        var target = await TargetClass(gymId, classId).SingleOrDefaultAsync(c => c.TrainerAccountId == actorId && !c.IsCancelled, cancellationToken);
        if (target is null || !await ActiveBookings(gymId, classId).AnyAsync(b => b.StudentId == studentId, cancellationToken))
            return ClassScheduleWriteStatus.NotFound;
        var now = clock.GetUtcNow().ToUniversalTime();
        if (now < target.StartsAt) return ClassScheduleWriteStatus.Conflict;

        var mark = await context.ClassAttendances.SingleOrDefaultAsync(a => a.GymId == gymId && a.ClassId == classId &&
            a.StudentId == studentId, cancellationToken);
        if (mark is null)
        {
            mark = new ClassAttendance { GymId = gymId, ClassId = classId, StudentId = studentId, Present = present, MarkedAt = now, MarkedBy = actorId };
            context.ClassAttendances.Add(mark);
        }
        else if (mark.Present != present)
        {
            mark.Present = present;
            mark.MarkedAt = now;
            mark.MarkedBy = actorId;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ClassScheduleWriteStatus.Saved;
    }
}
