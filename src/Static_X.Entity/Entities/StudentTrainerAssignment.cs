namespace Entity;

public sealed class StudentTrainerAssignment
{
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public string TrainerAccountId { get; set; } = string.Empty;
}
