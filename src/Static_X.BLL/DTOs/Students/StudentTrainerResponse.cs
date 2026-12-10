namespace BLL.DTOs.Students;

/// <summary>Reports the current trainer assignment for an existing ficha.</summary>
public sealed class StudentTrainerResponse
{
    public StudentTrainerResponse(int studentId, string? trainerAccountId)
    {
        StudentId = studentId;
        TrainerAccountId = trainerAccountId;
    }

    public int StudentId { get; }
    public string? TrainerAccountId { get; }
}
