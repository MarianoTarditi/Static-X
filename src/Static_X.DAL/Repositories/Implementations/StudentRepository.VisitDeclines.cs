using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Pages selected-gym follow-up candidates using persisted visits and payment coverage.</summary>
public sealed partial class StudentRepository
{
    /// <summary>Filters and orders candidates in the database before reading their weekly counts and context.</summary>
    public async Task<(IReadOnlyList<StudentVisitDeclineRow> Items, long TotalCount)> ReadVisitDeclinesAsync(int gymId,
        string actorId, Guid revision, DateOnly today, int minimumBaseline, int minimumDeclinePercent, int skip, int take,
        CancellationToken cancellationToken)
    {
        var authority = AuthorizedMovementGym(gymId, actorId, revision);
        var week1Start = today.AddDays(-28);
        var week2Start = today.AddDays(-21);
        var week3Start = today.AddDays(-14);
        var week4Start = today.AddDays(-7);
        var visits = context.ReceptionAttempts.Where(row => row.GymId == gymId &&
            (row.Reason == ReceptionReason.PaidCoverage || row.Reason == ReceptionReason.GracePeriod ||
                row.Reason == ReceptionReason.CoverageExpiringSoon || row.Reason == ReceptionReason.AuthorizedException ||
                row.Reason == ReceptionReason.DayPass) && row.BusinessDate <= today);
        var weekly = visits.Where(row => row.BusinessDate >= week1Start && row.BusinessDate < today).GroupBy(row => row.StudentId)
            .Select(group => new
            {
                StudentId = group.Key,
                Week1 = group.Sum(row => row.BusinessDate < week2Start ? 1L : 0L),
                Week2 = group.Sum(row => row.BusinessDate >= week2Start && row.BusinessDate < week3Start ? 1L : 0L),
                Week3 = group.Sum(row => row.BusinessDate >= week3Start && row.BusinessDate < week4Start ? 1L : 0L),
                Week4 = group.Sum(row => row.BusinessDate >= week4Start ? 1L : 0L)
            });
        var candidates = from student in context.Alumnos
                         join count in weekly on student.Id equals count.StudentId
                         let baseline = count.Week1 + count.Week2
                         let recent = count.Week3 + count.Week4
                         where student.GymId == gymId && student.IsActive && baseline >= minimumBaseline &&
                             recent * 100 <= baseline * (100 - minimumDeclinePercent)
                         select new { Student = student, Count = count, Recent = recent };

        var totalCount = await authority.Select(_ => (long?)candidates.LongCount()).SingleOrDefaultAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException();
        if (totalCount == 0) return ([], 0);

        var items = await candidates.Where(_ => authority.Any())
            .OrderByDescending(row => row.Recent == 0).ThenBy(row => row.Student.Id).Skip(skip).Take(take)
            .Select(row => new StudentVisitDeclineRow
            {
                StudentId = row.Student.Id,
                FirstName = row.Student.FirstName,
                LastName = row.Student.LastName,
                Week1 = row.Count.Week1,
                Week2 = row.Count.Week2,
                Week3 = row.Count.Week3,
                Week4 = row.Count.Week4,
                LastVisitDate = visits.Where(visit => visit.StudentId == row.Student.Id).OrderByDescending(visit => visit.BusinessDate)
                    .Select(visit => (DateOnly?)visit.BusinessDate).FirstOrDefault(),
                CoverageEndExclusive = context.Payments.Where(payment => payment.GymId == gymId &&
                        payment.StudentId == row.Student.Id && payment.VoidedAt == null)
                    .OrderByDescending(payment => payment.Sequence).Select(payment => (DateOnly?)payment.CoverageEndExclusive).FirstOrDefault()
            }).ToArrayAsync(cancellationToken);
        if (items.Length == 0 && !await authority.AnyAsync(cancellationToken)) throw new UnauthorizedAccessException();
        return (items, totalCount);
    }
}
