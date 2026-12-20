using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists a student's exercise marks per routine independently of replacement of routine content.</summary>
public sealed partial class RoutineRepository
{
    /// <summary>Reads marks for the requested routine, current revision and business date.</summary>
    public async Task<StudentExerciseCompletion[]?> ReadProgressAsync(int gymId, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, DateOnly date, CancellationToken cancellationToken)
    {
        var studentId = await ProgressStudents(gymId, accountId, membershipRevision)
            .Where(s => context.StudentRoutines.Any(r => r.Id == routineId && r.StudentId == s.Id && r.Revision == routineRevision))
            .Select(s => (int?)s.Id).SingleOrDefaultAsync(cancellationToken);
        return studentId is int id
            ? await ProgressMarks(id, routineId, routineRevision, date).AsNoTracking().OrderBy(c => c.DayPosition)
                .ThenBy(c => c.ExercisePosition).ToArrayAsync(cancellationToken)
            : null;
    }

    /// <summary>Sets or clears one mark after verifying the live scope, routine and exercise under the publication lock.</summary>
    public async Task<RoutineProgressWriteOutcome> SetCompletionAsync(int gymId, string accountId, Guid membershipRevision,
        int routineId, Guid routineRevision, DateOnly date, int day, int exercise, bool completed, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        var studentId = await ProgressStudents(gymId, accountId, membershipRevision).Select(s => (int?)s.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (studentId is not int id) return RoutineProgressWriteOutcome.Forbidden;
        if (!await context.StudentRoutines.AnyAsync(r => r.Id == routineId && r.StudentId == id && r.Revision == routineRevision, cancellationToken))
            return RoutineProgressWriteOutcome.StaleRoutine;
        if (!await context.Set<StudentRoutineExercise>().AnyAsync(e => e.RoutineId == routineId && e.DayPosition == day && e.Position == exercise, cancellationToken))
            return RoutineProgressWriteOutcome.ExerciseNotFound;

        var current = await ProgressMarks(id, routineId, routineRevision, date)
            .SingleOrDefaultAsync(c => c.DayPosition == day && c.ExercisePosition == exercise, cancellationToken);
        if (completed && current is null)
            context.Add(new StudentExerciseCompletion { StudentId = id, RoutineId = routineId, RoutineRevision = routineRevision, BusinessDate = date, DayPosition = day, ExercisePosition = exercise });
        else if (!completed && current is not null)
            context.Remove(current);

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return RoutineProgressWriteOutcome.Saved;
    }

    /// <summary>Scopes progress to the active student linked to the exact selected membership.</summary>
    private IQueryable<Student> ProgressStudents(int gymId, string accountId, Guid revision) =>
        context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == accountId && s.IsActive &&
            context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled) &&
            context.Users.Any(u => u.Id == accountId && u.IsEnabled && u.EmailConfirmed) &&
            context.GymMemberships.Any(m => m.GymId == gymId && m.AccountId == accountId && m.Role == AccountRole.Student &&
                m.Revision == revision && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended));

    /// <summary>Queries completion marks by their routine history partition.</summary>
    private IQueryable<StudentExerciseCompletion> ProgressMarks(int studentId, int routineId, Guid revision, DateOnly date) =>
        context.Set<StudentExerciseCompletion>().Where(c => c.StudentId == studentId && c.RoutineId == routineId && c.RoutineRevision == revision && c.BusinessDate == date);
}
