using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads class details through live selected authority and tenant-scoped projections.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Reads occupancy and class state without joining or selecting attendee identities.</summary>
    public async Task<(ClassDetailReadStatus Status, ClassOccupancyProjection? Detail)> ReadOccupancyAsync(
        int gymId, AccountRole role, string actorId, Guid membershipRevision, Guid classId, CancellationToken cancellationToken)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer)) return (ClassDetailReadStatus.Forbidden, null);
        var active = ActiveBookings(gymId, classId);
        var holds = LiveHolds(gymId, clock.GetUtcNow().ToUniversalTime()).Where(h => h.ClassId == classId);
        var query = from gym in AuthorizedDetailGyms(gymId, actorId, membershipRevision, role)
                    join target in TargetClass(gymId, classId) on gym.Id equals target.GymId into targets
                    from session in targets.DefaultIfEmpty()
                    select new
                    {
                        ClassId = (Guid?)session.Id,
                        Capacity = (int?)session.Capacity,
                        IsCancelled = (bool?)session.IsCancelled,
                        Count = session == null || session.IsCancelled ? 0 : active.Count(),
                        Holds = session == null || session.IsCancelled ? 0 : holds.Count()
                    };

        var row = await query.SingleOrDefaultAsync(cancellationToken);
        if (row is null) return (ClassDetailReadStatus.Forbidden, null);
        if (row.ClassId is null) return (ClassDetailReadStatus.NotFound, null);
        return (ClassDetailReadStatus.Found, new ClassOccupancyProjection(
            row.Capacity.GetValueOrDefault(), row.Count, row.IsCancelled.GetValueOrDefault(), row.Holds));
    }

    /// <summary>Reads a bounded name-only page through the same statement that checks administrator authority.</summary>
    public async Task<(ClassDetailReadStatus Status, IReadOnlyList<ClassEnrolleeProjection> Items)> ReadEnrolleesAsync(
        int gymId, string actorId, Guid membershipRevision, Guid classId, int skip, int take, CancellationToken cancellationToken)
    {
        var target = TargetClass(gymId, classId);
        var records = from booking in ActiveBookings(gymId, classId)
                      join session in target.Where(s => !s.IsCancelled) on new { booking.GymId, booking.ClassId }
                          equals new { session.GymId, ClassId = session.Id }
                      join student in context.Alumnos on new { booking.GymId, Id = booking.StudentId }
                          equals new { student.GymId, student.Id }
                      orderby booking.StudentId
                      select new { booking.ClassId, booking.StudentId, student.FirstName, student.LastName };

        // The left joins distinguish forbidden scope, missing class and an empty page without a separate authority check.
        var query = from gym in AuthorizedDetailGyms(gymId, actorId, membershipRevision, AccountRole.GymAdmin)
                    join occurrence in target on gym.Id equals occurrence.GymId into targets
                    from session in targets.DefaultIfEmpty()
                    join record in records.Skip(skip).Take(take) on session.Id equals record.ClassId into roster
                    from enrollee in roster.DefaultIfEmpty()
                    orderby enrollee.StudentId
                    select new { ClassId = (Guid?)session.Id, enrollee.FirstName, enrollee.LastName };

        var rows = await query.ToListAsync(cancellationToken);
        if (rows.Count == 0) return (ClassDetailReadStatus.Forbidden, []);
        if (rows[0].ClassId is null) return (ClassDetailReadStatus.NotFound, []);
        return (ClassDetailReadStatus.Found,
            rows.Where(row => row.FirstName is not null).Select(row => new ClassEnrolleeProjection(row.FirstName, row.LastName)).ToArray());
    }

    /// <summary>Restricts details to an enabled gym and its exact live actor, role and membership revision.</summary>
    private IQueryable<Gym> AuthorizedDetailGyms(int gymId, string actorId, Guid revision, AccountRole role)
    {
        var membership = EligibleMembership(gymId, actorId, role).Where(m => m.Revision == revision);
        return context.Gimnasios.AsNoTracking().Where(g => g.Id == gymId && g.IsEnabled && membership.Any());
    }

    /// <summary>Matches a class only within the selected gym, including cancelled occurrences.</summary>
    private IQueryable<GymClassSession> TargetClass(int gymId, Guid classId) =>
        context.GymClassSessions.AsNoTracking().Where(s => s.GymId == gymId && s.Id == classId);
}
