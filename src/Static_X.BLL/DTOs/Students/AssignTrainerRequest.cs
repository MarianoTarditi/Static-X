namespace BLL.DTOs.Students;

/// <summary>Identifies the selected trainer account.</summary>
public sealed class AssignTrainerRequest
{
    public AssignTrainerRequest() { }
    public string? TrainerAccountId { get; init; }
}
