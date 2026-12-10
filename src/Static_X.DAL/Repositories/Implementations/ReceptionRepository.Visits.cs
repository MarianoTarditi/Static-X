using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Queries open visits and records the first exit for a specific visit.</summary>
public sealed partial class ReceptionRepository
{
    /// <summary>Reads a bounded page of current occupants in the selected gym.</summary>
    public async Task<IReadOnlyList<ReceptionOccupant>> ListOccupantsAsync(int gymId, AccountRole role, string actorId, Guid revision,
        int afterStudentId, int limit, CancellationToken cancellationToken)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer) ||
            !await HasLiveMembershipAsync(gymId, role, actorId, revision, cancellationToken) ||
            !await context.Gimnasios.AnyAsync(gym => gym.Id == gymId && gym.IsEnabled, cancellationToken))
            throw new UnauthorizedAccessException();

        return await (from visit in OpenVisits(gymId)
                      join student in context.Alumnos on new { visit.GymId, visit.StudentId } equals new { student.GymId, StudentId = student.Id }
                      where visit.StudentId > afterStudentId
                      orderby visit.StudentId
                      select new ReceptionOccupant
                      {
                          VisitId = visit.OpeningAttemptId, StudentId = student.Id,
                          StudentName = student.FirstName + " " + student.LastName, EnteredAt = visit.OpeningAttempt.OccurredAt
                      }).Take(limit).ToArrayAsync(cancellationToken);
    }

    /// <summary>Closes only the visit identified by the selected staff member and preserves the original exit on retry.</summary>
    public async Task<bool> RecordExitAsync(int gymId, AccountRole role, string actorId, Guid revision, long visitId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (role is not (AccountRole.GymAdmin or AccountRole.Trainer)) throw new UnauthorizedAccessException();
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(gymId, role, actorId, revision, cancellationToken);
        var visit = await context.Set<ReceptionVisit>().Include(row => row.OpeningAttempt)
            .SingleOrDefaultAsync(row => row.GymId == gymId && row.OpeningAttemptId == visitId, cancellationToken);
        if (visit is null) return false;
        if (visit.ExitedAt is null)
        {
            visit.ExitedBy = actorId;
            visit.ExitedAt = now >= visit.OpeningAttempt.OccurredAt ? now : visit.OpeningAttempt.OccurredAt;
            await context.SaveChangesAsync(cancellationToken);
        }
        await tx.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Scopes occupancy to visits that have not been explicitly closed.</summary>
    private IQueryable<ReceptionVisit> OpenVisits(int gymId) =>
        context.Set<ReceptionVisit>().Where(visit => visit.GymId == gymId && visit.ExitedAt == null);
}
