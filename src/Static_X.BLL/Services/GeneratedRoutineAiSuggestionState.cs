namespace BLL;

/// <summary>Allows an open suggestion to be applied or discarded once.</summary>
public sealed class GeneratedRoutineAiSuggestionState : RoutineAiSuggestionLifecycleState
{
    public override bool CanApply => true;
    public override bool CanDiscard => true;
    public override Entity.RoutineAiSuggestionState Value => Entity.RoutineAiSuggestionState.Generated;
}
