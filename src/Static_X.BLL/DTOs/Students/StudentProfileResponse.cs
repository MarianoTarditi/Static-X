namespace BLL.DTOs.Students;

/// <summary>Contains one ficha with roster fields, the current trainer assignment and the recorded registration date.</summary>
public sealed class StudentProfileResponse
{
    public StudentProfileResponse(StudentRosterRowResponse student, DateOnly businessDate, string? trainerAccountId = null,
        DateOnly? registeredOn = null)
    {
        Student = student;
        BusinessDate = businessDate;
        TrainerAccountId = trainerAccountId;
        RegisteredOn = registeredOn;
    }

    public StudentRosterRowResponse Student { get; }
    public DateOnly BusinessDate { get; }
    public string? TrainerAccountId { get; }
    public DateOnly? RegisteredOn { get; }
}
