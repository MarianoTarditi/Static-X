using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Reads historical roster movement aggregates for the selected gym administrator.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Reads the recording cutoff and bounded monthly counts using live membership revision checks.</summary>
    public async Task<(DateTimeOffset? StartedAt, IReadOnlyList<StudentMovementMonth> Months)> ReadMovementsAsync(int gymId,
        string actorId, Guid revision, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var authority = AuthorizedMovementGym(gymId, actorId, revision);
        if (await ReadMovementCoverageAsync(gymId, actorId, revision, cancellationToken) is not { } startedAt) return (null, []);

        var coverageDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(startedAt, BusinessZone).DateTime);
        if (coverageDate > to) return (startedAt, []);
        var effectiveFrom = coverageDate > from ? coverageDate : from;
        var months = context.Set<StudentMovement>()
            .Where(row => row.GymId == gymId && row.BusinessDate >= effectiveFrom && row.BusinessDate <= to)
            .GroupBy(row => new { row.GymId, row.BusinessDate.Year, row.BusinessDate.Month })
            .Select(group => new { group.Key.GymId, group.Key.Year, group.Key.Month,
                Registrations = group.Sum(row => row.Kind == StudentMovementKind.Registration ? 1L : 0L),
                Deactivations = group.Sum(row => row.Kind == StudentMovementKind.Deactivation ? 1L : 0L),
                Reactivations = group.Sum(row => row.Kind == StudentMovementKind.Reactivation ? 1L : 0L) });
        var rows = await (from authorizedGym in authority
                          join month in months on authorizedGym equals month.GymId into aggregates
                          from month in aggregates.DefaultIfEmpty()
                          select new { Year = (int?)month.Year, Month = (int?)month.Month, Registrations = (long?)month.Registrations,
                              Deactivations = (long?)month.Deactivations, Reactivations = (long?)month.Reactivations })
            .ToArrayAsync(cancellationToken);
        if (rows.Length == 0) throw new UnauthorizedAccessException();
        return (startedAt, rows.Where(row => row.Year.HasValue).Select(row => new StudentMovementMonth(row.Year.GetValueOrDefault(),
            row.Month.GetValueOrDefault(), row.Registrations.GetValueOrDefault(), row.Deactivations.GetValueOrDefault(),
            row.Reactivations.GetValueOrDefault())).ToArray());
    }

    /// <summary>Reads the cutoff and distinguishes missing history from missing gym authority.</summary>
    public async Task<DateTimeOffset?> ReadMovementCoverageAsync(int gymId, string actorId, Guid revision, CancellationToken cancellationToken)
    {
        var coverage = await AuthorizedMovementGym(gymId, actorId, revision).Select(_ => new
        {
            StartedAt = context.Set<StudentMovementCoverage>().Where(row => row.Id == 1)
                .Select(row => (DateTimeOffset?)row.StartedAt).FirstOrDefault()
        }).SingleOrDefaultAsync(cancellationToken) ?? throw new UnauthorizedAccessException();
        return coverage.StartedAt;
    }

    /// <summary>Restricts historic roster reads to live selected administrator authority.</summary>
    private IQueryable<int> AuthorizedMovementGym(int gymId, string actorId, Guid revision) =>
        from membership in context.GymMemberships
        join gym in context.Gimnasios on membership.GymId equals gym.Id
        where gym.Id == gymId && gym.IsEnabled && membership.AccountId == actorId && membership.Revision == revision &&
            membership.Role == AccountRole.GymAdmin && membership.IsAccepted && membership.IsEnabled &&
            !membership.IsBlocked && !membership.StudentAccessSuspended
        select gym.Id;
}
