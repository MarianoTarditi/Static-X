namespace BLL.DTOs.Classes;

/// <summary>Identifies an enrolled student and their current attendance mark, if any.</summary>
public sealed class ClassAttendanceItemResponse
{
    public ClassAttendanceItemResponse(int studentId, string firstName, string lastName, bool? present)
    {
        StudentId = studentId;
        FirstName = firstName;
        LastName = lastName;
        Present = present;
    }

    public int StudentId { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public bool? Present { get; }
}
