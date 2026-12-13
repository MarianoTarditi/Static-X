using Entity;

namespace DAL.Repositories.Models;

public sealed class StudentMovementDetailRow
{
    public StudentMovementDetailRow(int studentId, string firstName, string lastName, DateOnly date, StudentMovementKind kind)
    {
        StudentId = studentId;
        FirstName = firstName;
        LastName = lastName;
        Date = date;
        Kind = kind;
    }

    public int StudentId { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public DateOnly Date { get; }
    public StudentMovementKind Kind { get; }
}
