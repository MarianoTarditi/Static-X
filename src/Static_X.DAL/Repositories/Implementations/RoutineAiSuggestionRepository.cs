using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists requester-owned suggestions only within live assigned coaching scope.</summary>
public sealed class RoutineAiSuggestionRepository : IRoutineAiSuggestionRepository
{
    private readonly StaticXDbContext context;
    private readonly TimeProvider timeProvider;

    /// <summary>Receives persistence and the UTC clock used for lifecycle timestamps.</summary>
    public RoutineAiSuggestionRepository(StaticXDbContext context, TimeProvider? timeProvider = null)
    {
        this.context = context;
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Revalidates assignment under the tenant lock and stores a new generated suggestion.</summary>
    public async Task<RoutineAiSuggestionWriteOutcome> InsertGeneratedAsync(int gymId, string requesterId, int studentId,
        RoutineAiSuggestion suggestion, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        if (!await TrainerCoachingScope.AssignedStudents(context, context.Alumnos.Where(s => s.Id == studentId),
                gymId, requesterId, membershipRevision).AnyAsync(cancellationToken))
            return RoutineAiSuggestionWriteOutcome.NotFound;

        // Scope, initial state and timestamps never come from the generated payload.
        var stored = new RoutineAiSuggestion
        {
            Id = suggestion.Id == Guid.Empty ? Guid.NewGuid() : suggestion.Id,
            GymId = gymId, StudentId = studentId, RequestedById = requesterId,
            State = RoutineAiSuggestionState.Generated, CreatedAt = timeProvider.GetUtcNow(),
            BriefJson = suggestion.BriefJson, DraftJson = suggestion.DraftJson, Generator = suggestion.Generator,
            Model = suggestion.Model, InputTokens = suggestion.InputTokens, OutputTokens = suggestion.OutputTokens
        };
        context.Add(stored);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        suggestion.Id = stored.Id;
        return RoutineAiSuggestionWriteOutcome.Stored;
    }

    /// <summary>Reads a detached requester-owned suggestion under the live tenant scope lock.</summary>
    public async Task<RoutineAiSuggestion?> FindAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        return await Scoped(gymId, requesterId, studentId, suggestionId, membershipRevision)
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Closes only a generated requester-owned suggestion without modifying publication or progress.</summary>
    public async Task<RoutineAiSuggestionWriteOutcome> DiscardAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        var query = Scoped(gymId, requesterId, studentId, suggestionId, membershipRevision);
        var suggestion = await query.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (suggestion is null) return RoutineAiSuggestionWriteOutcome.NotFound;
        if (suggestion.State != RoutineAiSuggestionState.Generated) return RoutineAiSuggestionWriteOutcome.Closed;
        var updated = await query.Where(s => s.State == RoutineAiSuggestionState.Generated).ExecuteUpdateAsync(setters => setters
            .SetProperty(s => s.State, RoutineAiSuggestionState.Discarded)
            .SetProperty(s => s.ResolvedAt, timeProvider.GetUtcNow()), cancellationToken);
        if (updated != 1) return RoutineAiSuggestionWriteOutcome.Closed;
        await transaction.CommitAsync(cancellationToken);
        return RoutineAiSuggestionWriteOutcome.Discarded;
    }

    /// <summary>Restricts suggestion identity to its requester and currently assigned same-gym student.</summary>
    private IQueryable<RoutineAiSuggestion> Scoped(int gymId, string requesterId, int studentId, Guid suggestionId, Guid? revision)
    {
        var students = TrainerCoachingScope.AssignedStudents(context, context.Alumnos.Where(student => student.Id == studentId),
            gymId, requesterId, revision);
        return context.Set<RoutineAiSuggestion>().Where(s => s.Id == suggestionId && s.GymId == gymId &&
            s.StudentId == studentId && s.RequestedById == requesterId && students.Any());
    }
}
