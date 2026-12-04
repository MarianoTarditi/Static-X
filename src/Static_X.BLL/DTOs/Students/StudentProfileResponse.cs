namespace BLL.DTOs.Students;

/// <summary>Contains one ficha with its roster fields and Buenos Aires reference date.</summary>
public sealed class StudentProfileResponse
{
    public StudentProfileResponse(StudentRosterRowResponse student, DateOnly businessDate)
    {
        Student = student;
        BusinessDate = businessDate;
    }

    public StudentRosterRowResponse Student { get; }
    public DateOnly BusinessDate { get; }
}
