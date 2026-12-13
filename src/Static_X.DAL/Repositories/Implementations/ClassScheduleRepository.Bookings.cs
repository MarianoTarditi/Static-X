using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads scoped Student reservations and serializes seat changes with other selected-gym writers.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Projects only upcoming active seats of the live Student's explicitly linked ficha in the selected gym.</summary>
    public async Task<IReadOnlyList<ClassBookingProjection>> ReadBookingsAsync(int gymId, string actorId, Guid membershipRevision,
        int skip, int take, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var membership = EligibleMembership(gymId, actorId, AccountRole.Student).Where(m => m.Revision == membershipRevision);
        var ficha = context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId && s.IsActive);
        var query =
            from booking in context.ClassBookings.AsNoTracking()
            join session in context.GymClassSessions on new { booking.GymId, booking.ClassId }
                equals new { session.GymId, ClassId = session.Id }
            where booking.GymId == gymId && booking.ReleasedAt == null && !session.IsCancelled && session.StartsAt > now &&
                ficha.Any(s => s.Id == booking.StudentId) && membership.Any() &&
                context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled)
            orderby session.StartsAt, session.Id
            select new ClassBookingProjection(session.Id, session.Name, session.StartsAt, session.EndsAt, session.Room);
        return await query.Skip(skip).Take(take).ToListAsync(cancellationToken);
    }

    /// <summary>Loads locked booking facts for the business decision and commits only the caller's permitted seat change.</summary>
    public async Task<ClassBookingWriteStatus> WriteBookingAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        bool release, Func<GymClassSession, bool, int, DateOnly?, DateOnly?, DateTimeOffset, ClassBookingWriteStatus> decide,
        Func<DateTimeOffset, DateOnly> businessDate, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await LockAndAuthorizeAsync(gymId, actorId, membershipRevision, AccountRole.Student, cancellationToken))
            return ClassBookingWriteStatus.Forbidden;

        var student = await context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == actorId)
            .Select(s => new { s.Id, s.IsActive }).SingleOrDefaultAsync(cancellationToken);
        if (student is null) return release ? ClassBookingWriteStatus.NotFound : ClassBookingWriteStatus.Forbidden;
        if (!release && !student.IsActive) return ClassBookingWriteStatus.CoverageRequired;

        var session = await context.GymClassSessions.AsNoTracking()
            .SingleOrDefaultAsync(s => s.GymId == gymId && s.Id == classId, cancellationToken);
        if (session is null) return ClassBookingWriteStatus.NotFound;

        var active = ActiveBookings(gymId, classId);
        var own = await active.SingleOrDefaultAsync(b => b.StudentId == student.Id, cancellationToken);
        var coverage = release ? null : await context.Payments
            .Where(p => p.GymId == gymId && p.StudentId == student.Id && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).Select(p => new { p.CoverageStart, p.CoverageEndExclusive })
            .FirstOrDefaultAsync(cancellationToken);

        var now = clock.GetUtcNow().ToUniversalTime();
        var occupied = !release && own is null ? await active.CountAsync(cancellationToken) +
            await LiveHolds(gymId, now).CountAsync(h => h.ClassId == classId, cancellationToken) : 0;
        var status = decide(session, own is not null, occupied, coverage?.CoverageStart, coverage?.CoverageEndExclusive, now);
        if (!release && own is null && status is ClassBookingWriteStatus.Saved or ClassBookingWriteStatus.Full &&
            await StudentsAtWeeklyLimit(gymId, session.StartsAt).ContainsAsync(student.Id, cancellationToken))
            return ClassBookingWriteStatus.WeeklyLimitReached;
        if (status != ClassBookingWriteStatus.Saved) return status;

        if (release && own is not null)
        {
            own.ReleasedAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }
        else if (!release && own is null)
        {
            if (await LiveHolds(gymId, now).AnyAsync(h => h.ClassId == classId && h.StudentId == student.Id, cancellationToken) ||
                await FirstEligibleWaiterAsync(gymId, session, businessDate(now), cancellationToken) is not null)
                return ClassBookingWriteStatus.WaitlistPriority;

            StageBooking(gymId, classId, student.Id, now);
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return status;
    }

    /// <summary>Stages a seat for the caller's locked transaction without saving or committing it.</summary>
    private void StageBooking(int gymId, Guid classId, int studentId, DateTimeOffset reservedAt) =>
        context.ClassBookings.Add(new ClassBooking
        {
            Id = Guid.NewGuid(), GymId = gymId, ClassId = classId, StudentId = studentId, ReservedAt = reservedAt
        });

    /// <summary>Scopes active seat queries to exactly one occurrence in the selected gym.</summary>
    private IQueryable<ClassBooking> ActiveBookings(int gymId, Guid classId) =>
        context.ClassBookings.Where(b => b.GymId == gymId && b.ClassId == classId && b.ReleasedAt == null);
}
