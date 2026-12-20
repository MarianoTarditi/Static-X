using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Queries and publishes student record routines within the authorized gym.</summary>
public sealed partial class RoutineRepository : IRoutineRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the context that manages student records and their routines.</summary>
    public RoutineRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Lists every routine of a same-gym ficha for live routine staff (GymAdmin or Trainer).</summary>
    public async Task<StudentRoutine[]?> ListForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null)
    {
        var students = StaffStudents(gymId, trainerId, studentId, revision);
        if (!await students.AnyAsync(cancellationToken)) return null;
        return await Load(context.StudentRoutines.Where(r => students.Any(s => s.Id == r.StudentId))).ToArrayAsync(cancellationToken);
    }

    /// <summary>Finds one routine of a same-gym ficha for live routine staff (GymAdmin or Trainer).</summary>
    public Task<StudentRoutine?> FindForTrainerAsync(int gymId, string trainerId, int studentId, int routineId, CancellationToken cancellationToken, Guid? revision = null)
    {
        var students = StaffStudents(gymId, trainerId, studentId, revision);
        return Load(context.StudentRoutines.Where(r => r.Id == routineId && students.Any(s => s.Id == r.StudentId))).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Lists the routines of the active student record explicitly linked to the account.</summary>
    public async Task<StudentRoutine[]?> ListForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken)
    {
        var students = LinkedStudents(gymId, accountId);
        if (!await students.AnyAsync(cancellationToken)) return null;
        return await Load(context.StudentRoutines.Where(r => students.Any(s => s.Id == r.StudentId))).ToArrayAsync(cancellationToken);
    }

    /// <summary>Finds one routine of the active student record explicitly linked to the account.</summary>
    public async Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, int routineId, CancellationToken cancellationToken)
    {
        var students = LinkedStudents(gymId, accountId);
        if (!await students.AnyAsync(cancellationToken)) return null;
        return new RoutineReadResult(await Load(context.StudentRoutines.Where(r => r.Id == routineId && students.Any(s => s.Id == r.StudentId)))
            .SingleOrDefaultAsync(cancellationToken));
    }

    /// <summary>Verifies current gym access, the staff member (GymAdmin or Trainer), the unique name and the revision before publishing under a lock.</summary>
    public async Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
        Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        if (!await LiveStaffAsync(gymId, trainerId, membershipRevision, cancellationToken))
            return new RoutineWriteResult(RoutineWriteOutcome.Forbidden);

        var studentId = publication.StudentId;
        var target = StaffStudents(gymId, trainerId, studentId, membershipRevision);
        if (!await target.AnyAsync(cancellationToken))
            return new RoutineWriteResult(RoutineWriteOutcome.NotFound);

        var routineId = publication.Id;
        var routines = context.StudentRoutines.Where(r => r.StudentId == studentId);
        if (routineId != 0 && !await routines.AnyAsync(r => r.Id == routineId, cancellationToken))
            return new RoutineWriteResult(RoutineWriteOutcome.NotFound);
        // Fold in memory so the rule is case-insensitive for accented names on every provider.
        var names = await routines.Where(r => r.Id != routineId).Select(r => r.Name).ToArrayAsync(cancellationToken);
        if (names.Any(name => string.Equals(name, publication.Name, StringComparison.InvariantCultureIgnoreCase)))
            return new RoutineWriteResult(RoutineWriteOutcome.DuplicateName);

        publication.Revision = Guid.NewGuid();
        if (routineId == 0)
        {
            if (expectedRevision is not null)
                return new RoutineWriteResult(RoutineWriteOutcome.RevisionConflict);
            context.StudentRoutines.Add(publication);
        }
        else
        {
            if (expectedRevision is not Guid expected)
                return new RoutineWriteResult(RoutineWriteOutcome.RevisionConflict);
            var updated = await routines.Where(r => r.Id == routineId && r.Revision == expected)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Revision, publication.Revision)
                    .SetProperty(r => r.Name, publication.Name)
                    .SetProperty(r => r.ReviewOn, publication.ReviewOn)
                    .SetProperty(r => r.Instructions, publication.Instructions), cancellationToken);
            if (updated == 0)
                return new RoutineWriteResult(RoutineWriteOutcome.RevisionConflict);

            // Delete before reusing position keys. The FK removes the old exercises in the same transaction.
            await context.Set<StudentRoutineDay>().Where(d => d.RoutineId == routineId).ExecuteDeleteAsync(cancellationToken);
            foreach (var day in publication.Days)
            {
                day.RoutineId = routineId;
                foreach (var exercise in day.Exercises) exercise.RoutineId = routineId;
            }
            context.Set<StudentRoutineDay>().AddRange(publication.Days);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RoutineWriteResult(RoutineWriteOutcome.Published, publication);
    }

    /// <summary>Deletes one routine of a ficha in the staff member's scope under the tenant lock.</summary>
    public async Task<RoutineWriteOutcome> DeleteAsync(int gymId, string trainerId, int studentId, int routineId,
        CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        if (!await LiveStaffAsync(gymId, trainerId, membershipRevision, cancellationToken))
            return RoutineWriteOutcome.Forbidden;

        var target = StaffStudents(gymId, trainerId, studentId, membershipRevision);
        var routine = context.StudentRoutines.Where(r => r.Id == routineId && r.StudentId == studentId && target.Any(s => s.Id == r.StudentId));
        if (!await routine.AnyAsync(cancellationToken))
            return RoutineWriteOutcome.NotFound;

        // Remove dependents explicitly so providers without cascading bulk deletes behave the same.
        await context.Set<StudentExerciseCompletion>().Where(c => c.RoutineId == routineId).ExecuteDeleteAsync(cancellationToken);
        await context.Set<StudentRoutineExercise>().Where(e => e.RoutineId == routineId).ExecuteDeleteAsync(cancellationToken);
        await context.Set<StudentRoutineDay>().Where(d => d.RoutineId == routineId).ExecuteDeleteAsync(cancellationToken);
        await routine.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RoutineWriteOutcome.Deleted;
    }

    /// <summary>Checks that the actor holds a live, accepted GymAdmin or Trainer membership in an enabled gym.</summary>
    private Task<bool> LiveStaffAsync(int gymId, string trainerId, Guid? membershipRevision, CancellationToken cancellationToken) =>
        context.GymMemberships.AnyAsync(m => m.AccountId == trainerId && m.GymId == gymId && (m.Role == AccountRole.Trainer || m.Role == AccountRole.GymAdmin) &&
            (membershipRevision == null || m.Revision == membershipRevision) && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended &&
            context.Users.Any(u => u.Id == trainerId && u.IsEnabled && u.EmailConfirmed) &&
            context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled), cancellationToken);

    /// <summary>Scopes one ficha to the live staff member's gym.</summary>
    private IQueryable<Student> StaffStudents(int gymId, string trainerId, int studentId, Guid? revision) =>
        TrainerCoachingScope.LiveStaffStudents(context, context.Alumnos.Where(s => s.Id == studentId), gymId, trainerId, revision);

    /// <summary>Scopes to the active ficha explicitly linked to the student account.</summary>
    private IQueryable<Student> LinkedStudents(int gymId, string accountId) =>
        context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == accountId && s.IsActive);

    /// <summary>Loads routines with ordered days and exercises, sorted by name for stable selectors.</summary>
    private IQueryable<StudentRoutine> Load(IQueryable<StudentRoutine> routines) =>
        routines.Include(r => r.Days.OrderBy(d => d.Position)).ThenInclude(d => d.Exercises.OrderBy(e => e.Position))
            .OrderBy(r => r.Name).ThenBy(r => r.Id).AsNoTracking().AsSingleQuery();
}
