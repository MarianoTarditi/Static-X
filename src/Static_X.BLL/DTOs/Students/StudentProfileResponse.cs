namespace BLL.DTOs.Students;

/// <summary>Contains one ficha with roster fields, current assignments and the recorded registration date.</summary>
public sealed class StudentProfileResponse
{
    public StudentProfileResponse(StudentRosterRowResponse student, DateOnly businessDate, string? trainerAccountId = null,
        long? planId = null, string? planName = null, DateOnly? registeredOn = null)
    {
        Student = student;
        BusinessDate = businessDate;
        TrainerAccountId = trainerAccountId;
        PlanId = planId;
        PlanName = planName;
        RegisteredOn = registeredOn;
    }

    public StudentRosterRowResponse Student { get; }
    public DateOnly BusinessDate { get; }
    public string? TrainerAccountId { get; }
    public long? PlanId { get; }
    public string? PlanName { get; }
    public DateOnly? RegisteredOn { get; }
}
