namespace BLL.DTOs.Students;

/// <summary>Represents one worksheet row with text-only input cells.</summary>
public sealed class StudentImportRow
{
    public StudentImportRow(int row, string? firstName, string? lastName, string? email)
    {
        Row = row;
        FirstName = firstName;
        LastName = lastName;
        Email = email;
    }

    public int Row { get; }
    public string? FirstName { get; }
    public string? LastName { get; }
    public string? Email { get; }
}
