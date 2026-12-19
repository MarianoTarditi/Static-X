namespace Entity;

/// <summary>Combines an authorized roster row with the current trainer assignment and recorded registration date.</summary>
public sealed class StudentProfileRow
{
    public StudentProfileRow(StudentRosterRow student, string? trainerAccountId, DateOnly? registeredOn)
    {
        Student = student;
        TrainerAccountId = trainerAccountId;
        RegisteredOn = registeredOn;
    }

    public StudentRosterRow Student { get; }
    public string? TrainerAccountId { get; }
    public DateOnly? RegisteredOn { get; }
}
