namespace BLL.Exceptions;

public sealed class RoutineAiUnavailableException : Exception
{
    public RoutineAiUnavailableException() : base("The routine generator is unavailable.") { }
}
