namespace BLL;

/// <summary>Rejects transitions from an already published suggestion.</summary>
public sealed class AppliedRoutineAiSuggestionState : RoutineAiSuggestionLifecycleState
{
    public override bool CanApply => false;
    public override bool CanDiscard => false;
    public override Entity.RoutineAiSuggestionState Value => Entity.RoutineAiSuggestionState.Applied;
}
