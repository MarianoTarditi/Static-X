namespace BLL.Exceptions;

public sealed class RoutineAiSuggestionClosedException : Exception
{
    public RoutineAiSuggestionClosedException() : base("Routine suggestion is no longer open.") { }
}
