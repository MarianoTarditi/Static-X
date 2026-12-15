namespace BLL.DTOs.Students;

/// <summary>Sets a DNI explicitly; a null value removes it.</summary>
public sealed class StudentDniRequest
{
    public StudentDniRequest() { }

    public required string? Dni { get; init; }
}
