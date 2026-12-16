using Entity;

namespace BLL;

/// <summary>Defines permitted transitions for a persisted routine suggestion.</summary>
public abstract class RoutineAiSuggestionLifecycleState
{
    public abstract bool CanApply { get; }
    public abstract bool CanDiscard { get; }
    public abstract Entity.RoutineAiSuggestionState Value { get; }

    /// <summary>Returns the terminal state for an allowed publication transition.</summary>
    public RoutineAiSuggestionLifecycleState Apply() => CanApply
        ? new AppliedRoutineAiSuggestionState() : throw new BLL.Exceptions.RoutineAiSuggestionClosedException();

    /// <summary>Returns the terminal state for an allowed discard transition.</summary>
    public RoutineAiSuggestionLifecycleState Discard() => CanDiscard
        ? new DiscardedRoutineAiSuggestionState() : throw new BLL.Exceptions.RoutineAiSuggestionClosedException();

    /// <summary>Selects the lifecycle behavior for a persisted state value.</summary>
    public static RoutineAiSuggestionLifecycleState From(Entity.RoutineAiSuggestionState value) => value switch
    {
        Entity.RoutineAiSuggestionState.Generated => new GeneratedRoutineAiSuggestionState(),
        Entity.RoutineAiSuggestionState.Applied => new AppliedRoutineAiSuggestionState(),
        Entity.RoutineAiSuggestionState.Discarded => new DiscardedRoutineAiSuggestionState(),
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };
}
