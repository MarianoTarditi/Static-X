namespace BLL.Exceptions;

public sealed class StudentDniUnavailableException : Exception
{
    public StudentDniUnavailableException() : base("Student DNI lookup is not configured.") { }
}
