using BLL;
using BLL.DTOs.Students;
using BLL.Exceptions;
using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Xunit;

namespace Static_X.Tests;

public sealed class RoutineAiSuggestionServiceTests
{
    [Fact]
    public async Task Generate_UsesMinimizedBriefAndValidatedContent_WithoutPublishing()
    {
        var routines = new RoutinesFake();
        var suggestions = new SuggestionsFake();
        var generator = new GeneratorFake(new TemplateRoutineDraftGenerator());
        var service = new RoutineAiSuggestionService(routines, suggestions, generator, TestMapper.Instance);

        var response = await service.GenerateAsync(1, AccountRole.Trainer, "trainer", 2, Brief(), default);

        Assert.NotNull(response);
        Assert.Equal(RoutineAiSuggestionState.Generated, response.State);
        Assert.Equal("template", response.Generator);
        Assert.Equal(2, response.Draft.Days.Count);
        Assert.DoesNotContain("private", suggestions.Stored!.BriefJson);
        Assert.DoesNotContain("private", generator.Received!.AdditionalInstructions ?? string.Empty);
        Assert.Null(suggestions.Stored.AppliedRoutineRevision);
        Assert.False(routines.Published);
    }

    [Fact]
    public async Task Generate_RejectsInvalidOutputBeforeStorage()
    {
        var suggestions = new SuggestionsFake();
        var generator = new GeneratorFake(new InvalidGenerator());
        var service = new RoutineAiSuggestionService(new RoutinesFake(), suggestions, generator, TestMapper.Instance);

        await Assert.ThrowsAsync<RoutineAiDeclinedException>(() => service.GenerateAsync(1, AccountRole.Trainer, "trainer", 2, Brief(), default));
        Assert.Null(suggestions.Stored);
    }

    [Fact]
    public async Task Generate_RevokedAssignmentNeverCallsGenerator()
    {
        var routines = new RoutinesFake { Assigned = false };
        var generator = new GeneratorFake(new TemplateRoutineDraftGenerator());
        var service = new RoutineAiSuggestionService(routines, new SuggestionsFake(), generator, TestMapper.Instance);

        Assert.Null(await service.GenerateAsync(1, AccountRole.Trainer, "trainer", 2, Brief(), default));
        Assert.Null(generator.Received);
    }

    [Fact]
    public async Task Discard_ClosesOnlyAnOpenOwnedSuggestion()
    {
        var suggestions = new SuggestionsFake { Stored = new RoutineAiSuggestion { Id = Guid.NewGuid(), State = RoutineAiSuggestionState.Generated } };
        var service = new RoutineAiSuggestionService(new RoutinesFake(), suggestions, new GeneratorFake(new TemplateRoutineDraftGenerator()), TestMapper.Instance);

        Assert.True(await service.DiscardAsync(1, AccountRole.Trainer, "trainer", 2, suggestions.Stored.Id, default));
        Assert.Equal(RoutineAiSuggestionState.Discarded, suggestions.Stored.State);
        await Assert.ThrowsAsync<RoutineAiSuggestionClosedException>(() => service.DiscardAsync(1, AccountRole.Trainer, "trainer", 2, suggestions.Stored.Id, default));
    }

    [Fact]
    public void Lifecycle_AllowsOnlyGeneratedToReachTerminalStates()
    {
        var open = RoutineAiSuggestionLifecycleState.From(RoutineAiSuggestionState.Generated);
        Assert.Equal(RoutineAiSuggestionState.Applied, open.Apply().Value);
        Assert.Equal(RoutineAiSuggestionState.Discarded, open.Discard().Value);
        foreach (var state in new[] { RoutineAiSuggestionState.Applied, RoutineAiSuggestionState.Discarded })
        {
            var closed = RoutineAiSuggestionLifecycleState.From(state);
            Assert.Throws<RoutineAiSuggestionClosedException>(() => closed.Apply());
            Assert.Throws<RoutineAiSuggestionClosedException>(() => closed.Discard());
        }
    }

    [Fact]
    public async Task Template_AvoidsKneeFlexionWhenRestrictionIsPresent()
    {
        var brief = new RoutineAiBriefRequest
        {
            Goal = "strength", Level = "beginner", DaysPerWeek = 3, MinutesPerSession = 45,
            Restrictions = ["limited-knee-flexion"]
        };
        var generation = await new TemplateRoutineDraftGenerator().GenerateAsync(brief, default);
        Assert.Equal(3, generation.Draft.Days.Length);
        Assert.All(generation.Draft.Days, day => Assert.Equal("Caminata suave", Assert.Single(day!.Exercises)!.Name));
    }

    private static RoutineAiBriefRequest Brief() => new RoutineAiBriefRequest
    {
        Goal = "strength", Level = "beginner", DaysPerWeek = 2, MinutesPerSession = 45,
        Equipment = ["bodyweight"], Restrictions = ["low-impact"], AdditionalInstructions = "private diagnosis"
    };

    private sealed class GeneratorFake : BLL.Services.Interfaces.IRoutineDraftGenerator
    {
        private readonly BLL.Services.Interfaces.IRoutineDraftGenerator inner;
        public GeneratorFake(BLL.Services.Interfaces.IRoutineDraftGenerator inner) { this.inner = inner; }
        public RoutineAiBriefRequest? Received { get; private set; }
        public Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken)
        {
            Received = brief;
            return inner.GenerateAsync(brief, cancellationToken);
        }
    }

    private sealed class InvalidGenerator : BLL.Services.Interfaces.IRoutineDraftGenerator
    {
        public Task<RoutineDraftGeneration> GenerateAsync(RoutineAiBriefRequest brief, CancellationToken cancellationToken) =>
            Task.FromResult(new RoutineDraftGeneration(new PublishRoutineRequest { Days = [new RoutineDayRequest
            { Exercises = [new RoutineExerciseRequest { Name = "Invalid", Sets = 0, Repetitions = 5 }] }] }, "fake"));
    }

    private sealed class SuggestionsFake : IRoutineAiSuggestionRepository
    {
        public RoutineAiSuggestion? Stored { get; set; }
        public Task<RoutineAiSuggestionWriteOutcome> InsertGeneratedAsync(int gymId, string requesterId, int studentId,
            RoutineAiSuggestion suggestion, CancellationToken cancellationToken, Guid? membershipRevision = null)
        {
            suggestion.Id = Guid.NewGuid();
            Stored = suggestion;
            return Task.FromResult(RoutineAiSuggestionWriteOutcome.Stored);
        }
        public Task<RoutineAiSuggestion?> FindAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
            CancellationToken cancellationToken, Guid? membershipRevision = null) => Task.FromResult(Stored?.Id == suggestionId ? Stored : null);
        public Task<RoutineAiSuggestionWriteOutcome> DiscardAsync(int gymId, string requesterId, int studentId, Guid suggestionId,
            CancellationToken cancellationToken, Guid? membershipRevision = null)
        {
            if (Stored?.State != RoutineAiSuggestionState.Generated) return Task.FromResult(RoutineAiSuggestionWriteOutcome.Closed);
            Stored.State = RoutineAiSuggestionState.Discarded;
            return Task.FromResult(RoutineAiSuggestionWriteOutcome.Discarded);
        }
    }

    private sealed class RoutinesFake : IRoutineRepository
    {
        public bool Assigned { get; set; } = true;
        public bool Published { get; private set; }
        public Task<RoutineReadResult?> FindForTrainerAsync(int gymId, string trainerId, int studentId, CancellationToken cancellationToken, Guid? revision = null) =>
            Task.FromResult<RoutineReadResult?>(Assigned ? new RoutineReadResult(null) : null);
        public Task<RoutineReadResult?> FindForStudentAsync(int gymId, string accountId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<StudentExerciseCompletion[]?> ReadProgressAsync(int gymId, string accountId, Guid membershipRevision,
            Guid routineRevision, DateOnly date, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<RoutineProgressWriteOutcome> SetCompletionAsync(int gymId, string accountId, Guid membershipRevision,
            Guid routineRevision, DateOnly date, int day, int exercise, bool completed, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<RoutineWriteResult> PublishAsync(int gymId, string trainerId, StudentRoutine publication,
            Guid? expectedRevision, CancellationToken cancellationToken, Guid? membershipRevision = null, Guid? aiSuggestionId = null)
        {
            Published = true;
            throw new NotImplementedException();
        }
    }
}
