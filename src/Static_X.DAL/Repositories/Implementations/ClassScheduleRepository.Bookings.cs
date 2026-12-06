using System.Data;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Serializes Student seat changes with class, membership and payment writers in the selected gym.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Loads locked booking facts for the business decision and commits only the caller's permitted seat change.</summary>
    public async Task<ClassBookingWriteStatus> WriteBookingAsync(int gymId, string actorId, Guid membershipRevision, Guid classId,
        bool release, Func<GymClassSession, bool, int, DateOnly?, DateOnly?, DateTimeOffset, ClassBookingWriteStatus> decide,
        CancellationToken cancellationToken)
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
        var occupied = !release && own is null ? await active.CountAsync(cancellationToken) : 0;
        var coverage = release ? null : await context.Payments
            .Where(p => p.GymId == gymId && p.StudentId == student.Id && p.VoidedAt == null)
            .OrderByDescending(p => p.Sequence).Select(p => new { p.CoverageStart, p.CoverageEndExclusive })
            .FirstOrDefaultAsync(cancellationToken);

        var now = clock.GetUtcNow().ToUniversalTime();
        var status = decide(session, own is not null, occupied, coverage?.CoverageStart, coverage?.CoverageEndExclusive, now);
        if (status != ClassBookingWriteStatus.Saved) return status;

        if (release && own is not null)
        {
            own.ReleasedAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }
        else if (!release && own is null)
        {
            context.ClassBookings.Add(new ClassBooking
            {
                Id = Guid.NewGuid(), GymId = gymId, ClassId = classId, StudentId = student.Id, ReservedAt = now
            });
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return status;
    }

    /// <summary>Scopes active seat queries to exactly one occurrence in the selected gym.</summary>
    private IQueryable<ClassBooking> ActiveBookings(int gymId, Guid classId) =>
        context.ClassBookings.Where(b => b.GymId == gymId && b.ClassId == classId && b.ReleasedAt == null);
}
