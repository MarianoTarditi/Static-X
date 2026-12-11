namespace Entity;

/// <summary>Combines an authorized roster row with the current assignments and recorded registration date.</summary>
public sealed class StudentProfileRow
{
    public StudentProfileRow(StudentRosterRow student, string? trainerAccountId, long? planId, string? planName, DateOnly? registeredOn)
    {
        Student = student;
        TrainerAccountId = trainerAccountId;
        PlanId = planId;
        PlanName = planName;
        RegisteredOn = registeredOn;
    }

    public StudentRosterRow Student { get; }
    public string? TrainerAccountId { get; }
    public long? PlanId { get; }
    public string? PlanName { get; }
    public DateOnly? RegisteredOn { get; }
}
