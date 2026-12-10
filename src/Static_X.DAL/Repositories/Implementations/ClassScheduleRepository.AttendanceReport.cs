using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Aggregates class attendance without materializing student records.</summary>
public sealed partial class ClassScheduleRepository
{
    /// <summary>Counts present marks per occurrence in a bounded UTC window while enforcing live tenant authority.</summary>
    public async Task<IReadOnlyList<ClassAttendanceReportProjection>> ReadAttendanceReportAsync(int gymId, string actorId,
        Guid revision, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var counts = from session in context.GymClassSessions
                     join mark in context.ClassAttendances on new { session.GymId, ClassId = session.Id }
                         equals new { mark.GymId, mark.ClassId }
                     where session.GymId == gymId && !session.IsCancelled && session.StartsAt >= fromUtc &&
                         session.StartsAt < toUtc && mark.Present
                     group mark by new { session.GymId, session.Id, session.Name, session.StartsAt } into occurrence
                     select new { occurrence.Key.GymId, occurrence.Key.Name, occurrence.Key.StartsAt, Count = occurrence.LongCount() };

        var rows = await (from gym in AuthorizedDetailGyms(gymId, actorId, revision, AccountRole.GymAdmin)
                          join count in counts on gym.Id equals count.GymId into activityCounts
                          from count in activityCounts.DefaultIfEmpty()
                          select new { count.Name, StartsAt = (DateTimeOffset?)count.StartsAt, Count = (long?)count.Count })
            .ToArrayAsync(cancellationToken);

        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return rows.Where(row => row.StartsAt.HasValue && row.Count.HasValue)
            .Select(row => new ClassAttendanceReportProjection(row.Name, row.StartsAt.GetValueOrDefault(), row.Count.GetValueOrDefault()))
            .ToArray();
    }
}
