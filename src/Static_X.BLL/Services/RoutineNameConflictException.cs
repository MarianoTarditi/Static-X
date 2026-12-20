namespace BLL.Exceptions;

public sealed class RoutineNameConflictException : Exception
{
    public RoutineNameConflictException() : base("Another routine of the student already uses this name.") { }
}
