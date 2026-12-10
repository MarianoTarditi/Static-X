namespace BLL.DTOs.Students;

/// <summary>Reports the status and optional new ficha identifier for a worksheet row.</summary>
public sealed class StudentImportResult
{
    public StudentImportResult(int row, string? firstName, string? lastName, string? email, string status, int? studentId = null)
    {
        Row = row;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
        Status = status;
        StudentId = studentId;
    }

    public int Row { get; }
    public string? FirstName { get; }
    public string? LastName { get; }
    public string? Email { get; }
    public string Status { get; }
    public int? StudentId { get; }
}
