namespace BLL.Exceptions;

public sealed class RoutineAiDeclinedException : Exception
{
    public RoutineAiDeclinedException() : base("The routine generator returned invalid content.") { }
}
