namespace BLL;

/// <summary>Rejects transitions from an intentionally abandoned suggestion.</summary>
public sealed class DiscardedRoutineAiSuggestionState : RoutineAiSuggestionLifecycleState
{
    public override bool CanApply => false;
    public override bool CanDiscard => false;
    public override Entity.RoutineAiSuggestionState Value => Entity.RoutineAiSuggestionState.Discarded;
}
