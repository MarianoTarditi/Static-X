using Entity;

namespace BLL.DTOs.Students;

/// <summary>Describes a recorded movement with the current name of the student ficha.</summary>
public sealed class StudentMovementDetailResponse
{
    public StudentMovementDetailResponse(int studentId, string studentName, DateOnly date, StudentMovementKind kind)
    {
        StudentId = studentId;
        StudentName = studentName;
        Date = date;
        Kind = kind;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly Date { get; }
    public StudentMovementKind Kind { get; }
}
