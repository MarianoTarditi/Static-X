using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Queries and publishes student record routines within the authorized gym.</summary>
public sealed partial class RoutineRepository : IRoutineRepository
{
    private readonly StaticXDbContext context;
    private readonly TimeProvider timeProvider;

    /// <summary>Receives the context that manages student records and their routines.</summary>
    public RoutineRepository(StaticXDbContext context, TimeProvider? timeProvider = null)
    {
        this.context = context;
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Finds the current routine only for an assigned ficha.</summary>
    public Task<RoutineReadResult?> FindForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null) =>
        FindAsync(TrainerCoachingScope.AssignedStudents(context, context.Alumnos.Where(s => s.Id == studentId), gymId, trainerId, revision), cancellationToken);

    /// <summary>Finds the current routine for the active student record explicitly linked to the account.</summary>
    public Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken) =>
        FindAsync(context.Alumnos.Where(s => s.GymId == gymId && s.AccountId == accountId && s.IsActive), cancellationToken);

    /// <summary>Distinguishes a missing student record from one without a routine and loads content in order.</summary>
    private Task<RoutineReadResult?> FindAsync(IQueryable<Student> students, CancellationToken cancellationToken)
    {
        var routines = context.StudentRoutines.Include(r => r.Days.OrderBy(d => d.Position))
            .ThenInclude(d => d.Exercises.OrderBy(e => e.Position));
        return (from student in students
                join routine in routines on student.Id equals routine.StudentId into matches
                from routine in matches.DefaultIfEmpty()
                select new RoutineReadResult(routine))
            .AsNoTracking().AsSingleQuery().SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Verifies current gym access, the trainer and revision before publishing under a lock.</summary>
    public async Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
        Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null, Guid? aiSuggestionId = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);

        if (!await context.GymMemberships.AnyAsync(m => m.AccountId == trainerId && m.GymId == gymId && m.Role == AccountRole.Trainer &&
                (membershipRevision == null || m.Revision == membershipRevision) && m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended &&
                context.Users.Any(u => u.Id == trainerId && u.IsEnabled && u.EmailConfirmed) &&
                context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled), cancellationToken))
            return new RoutineWriteResult(RoutineWriteOutcome.Forbidden);

        var studentId = publication.StudentId;
        var target = TrainerCoachingScope.AssignedStudents(context, context.Alumnos.Where(s => s.Id == studentId), gymId, trainerId, membershipRevision);
        if (!await target.AnyAsync(cancellationToken))
            return new RoutineWriteResult(RoutineWriteOutcome.NotFound);

        var suggestions = context.Set<RoutineAiSuggestion>().Where(s => s.Id == aiSuggestionId &&
            s.GymId == gymId && s.StudentId == studentId && s.RequestedById == trainerId);
        if (aiSuggestionId is not null)
        {
            var suggestion = await suggestions.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (suggestion is null) return new RoutineWriteResult(RoutineWriteOutcome.NotFound);
            if (suggestion.State != RoutineAiSuggestionState.Generated)
                return new RoutineWriteResult(RoutineWriteOutcome.SuggestionClosed);
        }

        // Video publication and deletion use the same gym lock as routine publication.
        var videoIds = publication.Days.SelectMany(day => day.Exercises).Select(exercise => exercise.VideoId)
            .OfType<Guid>().Distinct().ToArray();
        if (videoIds.Length > 0 && await context.Set<LibraryVideo>()
            .CountAsync(video => video.GymId == gymId && video.Category == "exercise" && videoIds.Contains(video.Id), cancellationToken) != videoIds.Length)
            return new RoutineWriteResult(RoutineWriteOutcome.VideoUnavailable);

        var existing = context.StudentRoutines.Where(r => target.Any(s => s.Id == r.StudentId));
        publication.Revision = Guid.NewGuid();
        if (expectedRevision is null)
        {
            if (await existing.AnyAsync(cancellationToken))
                return new RoutineWriteResult(RoutineWriteOutcome.RevisionConflict);
            context.StudentRoutines.Add(publication);
        }
        else
        {
            var updated = await existing.Where(r => r.Revision == expectedRevision.Value)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Revision, publication.Revision)
                    .SetProperty(r => r.Title, publication.Title)
                    .SetProperty(r => r.ReviewOn, publication.ReviewOn)
                    .SetProperty(r => r.Instructions, publication.Instructions), cancellationToken);
            if (updated == 0)
                return new RoutineWriteResult(RoutineWriteOutcome.RevisionConflict);

            // Delete before reusing position keys. The FK removes the old exercises in the same transaction.
            await context.Set<StudentRoutineDay>().Where(d => target.Any(s => s.Id == d.StudentId))
                .ExecuteDeleteAsync(cancellationToken);
            context.Set<StudentRoutineDay>().AddRange(publication.Days);
        }

        if (aiSuggestionId is not null)
        {
            var applied = await suggestions.Where(s => s.State == RoutineAiSuggestionState.Generated).ExecuteUpdateAsync(setters => setters
                .SetProperty(s => s.State, RoutineAiSuggestionState.Applied)
                .SetProperty(s => s.ResolvedAt, timeProvider.GetUtcNow())
                .SetProperty(s => s.AppliedRoutineRevision, publication.Revision), cancellationToken);
            if (applied != 1) return new RoutineWriteResult(RoutineWriteOutcome.SuggestionClosed);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new RoutineWriteResult(RoutineWriteOutcome.Published, publication);
    }
}
