using System.Text.Json.Serialization;

namespace BLL.DTOs.Students;

/// <summary>Represents one named routine of a student and its current revision.</summary>
public sealed class RoutineResponse
{
    public RoutineResponse(int id, string name, Guid revision, string? instructions, IReadOnlyList<RoutineDayResponse> days, DateOnly? reviewOn = null)
    {
        Id = id;
        Name = name;
        Revision = revision;
        Instructions = instructions;
        Days = days;
        ReviewOn = reviewOn;
    }

    public int Id { get; }
    public string Name { get; }
    public Guid Revision { get; }
    public string? Instructions { get; }
    public IReadOnlyList<RoutineDayResponse> Days { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? ReviewOn { get; }
}
