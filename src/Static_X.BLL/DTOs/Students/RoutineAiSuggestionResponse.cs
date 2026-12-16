using Entity;

namespace BLL.DTOs.Students;

/// <summary>Returns the validated content and lifecycle of a generated suggestion.</summary>
public sealed class RoutineAiSuggestionResponse
{
    public RoutineAiSuggestionResponse(Guid id, RoutineAiSuggestionState state, RoutineAiDraftResponse draft, string generator, string notice)
    {
        Id = id;
        State = state;
        Draft = draft;
        Generator = generator;
        Notice = notice;
    }

    public Guid Id { get; }
    public RoutineAiSuggestionState State { get; }
    public RoutineAiDraftResponse Draft { get; }
    public string Generator { get; }
    public string Notice { get; }
}
