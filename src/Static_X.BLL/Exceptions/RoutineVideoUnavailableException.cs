namespace BLL.Exceptions;

public sealed class RoutineVideoUnavailableException : Exception
{
    public RoutineVideoUnavailableException() : base("A routine video is unavailable in the selected gym.") { }
}
