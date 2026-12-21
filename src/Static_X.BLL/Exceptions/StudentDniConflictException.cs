namespace BLL.Exceptions;

/// <summary>Signals that the DNI already belongs to another ficha of the selected gym.</summary>
public sealed class StudentDniConflictException : Exception
{
    public StudentDniConflictException() : base("A student with this DNI already exists in this gym.")
    {
    }
}
