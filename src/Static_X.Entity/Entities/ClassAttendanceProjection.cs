namespace Entity;

public sealed class ClassAttendanceProjection
{
    public ClassAttendanceProjection(int studentId, string firstName, string lastName, bool? present)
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
