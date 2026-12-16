using System.Text.Json;
using AutoMapper;
using BLL.DTOs.Students;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;

namespace BLL;

/// <summary>Generates validated suggestions and resolves only the requesting trainer's open drafts.</summary>
public sealed class RoutineAiSuggestionService : IRoutineAiSuggestionService
{
    private static readonly HashSet<string> Goals = new(StringComparer.Ordinal) { "strength", "hypertrophy", "fat-loss", "endurance", "general-health" };
    private static readonly HashSet<string> Levels = new(StringComparer.Ordinal) { "beginner", "intermediate", "advanced" };
    private static readonly HashSet<string> Equipment = new(StringComparer.Ordinal) { "bodyweight", "dumbbells", "barbell", "machines", "bands", "cardio" };
    private static readonly HashSet<string> Restrictions = new(StringComparer.Ordinal) { "no-jumping", "no-overhead", "low-impact", "limited-knee-flexion" };
    private readonly IRoutineRepository routines;
    private readonly IRoutineAiSuggestionRepository suggestions;
    private readonly IRoutineDraftGenerator generator;
    private readonly IMapper mapper;

    /// <summary>Receives scoped persistence, generation strategy and response mapping.</summary>
    public RoutineAiSuggestionService(IRoutineRepository routines, IRoutineAiSuggestionRepository suggestions,
        IRoutineDraftGenerator generator, IMapper mapper)
    {
        this.routines = routines;
        this.suggestions = suggestions;
        this.generator = generator;
        this.mapper = mapper;
    }

    /// <summary>Minimizes the brief, validates generated content and stores it only if scope remains live.</summary>
    public async Task<RoutineAiSuggestionResponse?> GenerateAsync(int gymId, AccountRole role, string trainerId, int studentId,
        RoutineAiBriefRequest brief, CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireTrainer(gymId, role, trainerId, studentId);
        var safe = Normalize(brief);
        if (await routines.FindForTrainerAsync(gymId, trainerId, studentId, cancellationToken, membershipRevision) is null)
            return null;

        var generated = await generator.GenerateAsync(safe, cancellationToken);
        if (generated?.Draft is null || string.IsNullOrWhiteSpace(generated.Generator) || generated.Generator.Length > 32 ||
            generated.Model?.Length > 200 || generated.InputTokens < 0 || generated.OutputTokens < 0)
            throw new RoutineAiDeclinedException();

        StudentRoutine draft;
        try
        {
            draft = RoutinePublicationBuilder.Build(studentId, generated.Draft);
        }
        catch (ArgumentException)
        {
            throw new RoutineAiDeclinedException();
        }
        if (draft.Days.SelectMany(day => day.Exercises).Any(exercise => exercise.VideoId is not null))
            throw new RoutineAiDeclinedException();

        var suggestion = new RoutineAiSuggestion
        {
            BriefJson = JsonSerializer.Serialize(safe),
            DraftJson = JsonSerializer.Serialize(generated.Draft),
            Generator = generated.Generator,
            Model = generated.Model,
            InputTokens = generated.InputTokens,
            OutputTokens = generated.OutputTokens
        };
        var outcome = await suggestions.InsertGeneratedAsync(gymId, trainerId, studentId, suggestion, cancellationToken, membershipRevision);
        if (outcome == RoutineAiSuggestionWriteOutcome.NotFound) return null;
        if (outcome != RoutineAiSuggestionWriteOutcome.Stored) throw new InvalidOperationException("Unexpected suggestion write outcome.");
        var response = new RoutineAiDraftResponse(draft.Title, draft.Instructions,
            draft.Days.OrderBy(day => day.Position).Select(day => mapper.Map<RoutineDayResponse>(day)).ToArray(), draft.ReviewOn);
        var notice = generated.Generator == "template"
            ? "Borrador creado con una plantilla. Revisalo y ajustalo antes de publicar."
            : "Borrador generado con IA. Revisalo y ajustalo antes de publicar.";
        return new RoutineAiSuggestionResponse(suggestion.Id, Entity.RoutineAiSuggestionState.Generated, response, generated.Generator, notice);
    }

    /// <summary>Discards a requester-owned suggestion only while it is open and the assignment is live.</summary>
    public async Task<bool> DiscardAsync(int gymId, AccountRole role, string trainerId, int studentId, Guid suggestionId,
        CancellationToken cancellationToken, Guid? membershipRevision = null)
    {
        RequireTrainer(gymId, role, trainerId, studentId);
        if (suggestionId == Guid.Empty) throw new ArgumentException("A suggestion identifier is required.", nameof(suggestionId));
        var suggestion = await suggestions.FindAsync(gymId, trainerId, studentId, suggestionId, cancellationToken, membershipRevision);
        if (suggestion is null) return false;
        _ = RoutineAiSuggestionLifecycleState.From(suggestion.State).Discard();
        return await suggestions.DiscardAsync(gymId, trainerId, studentId, suggestionId, cancellationToken, membershipRevision) switch
        {
            RoutineAiSuggestionWriteOutcome.Discarded => true,
            RoutineAiSuggestionWriteOutcome.NotFound => false,
            RoutineAiSuggestionWriteOutcome.Closed => throw new RoutineAiSuggestionClosedException(),
            _ => throw new InvalidOperationException("Unexpected suggestion discard outcome.")
        };
    }

    /// <summary>Allows only a selected, assigned trainer with a valid target identifier.</summary>
    private static void RequireTrainer(int gymId, AccountRole role, string trainerId, int studentId)
    {
        if (gymId <= 0 || role != AccountRole.Trainer || string.IsNullOrWhiteSpace(trainerId))
            throw new UnauthorizedAccessException();
        if (studentId <= 0) throw new ArgumentOutOfRangeException(nameof(studentId));
    }

    /// <summary>Whitelists non-identifying training options and drops free-form text before generation.</summary>
    private static RoutineAiBriefRequest Normalize(RoutineAiBriefRequest brief)
    {
        ArgumentNullException.ThrowIfNull(brief);
        if (!Goals.Contains(brief.Goal) || !Levels.Contains(brief.Level) || brief.DaysPerWeek is < 1 or > 7 ||
            brief.MinutesPerSession is < 15 or > 180 || brief.Equipment is null || brief.Restrictions is null ||
            brief.Equipment.Length > 6 || brief.Restrictions.Length > 4 ||
            brief.Equipment.Any(value => !Equipment.Contains(value)) || brief.Restrictions.Any(value => !Restrictions.Contains(value)) ||
            brief.AdditionalInstructions?.Length > 1000)
            throw new ArgumentException("Invalid routine generation brief.", nameof(brief));
        return new RoutineAiBriefRequest
        {
            Goal = brief.Goal, Level = brief.Level, DaysPerWeek = brief.DaysPerWeek,
            MinutesPerSession = brief.MinutesPerSession, Equipment = brief.Equipment.Distinct().ToArray(),
            Restrictions = brief.Restrictions.Distinct().ToArray()
        };
    }
}
