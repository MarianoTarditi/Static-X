using System.Text.Json.Serialization;

namespace BLL.DTOs.Students;

/// <summary>Identifies one routine of a student for selectors, with its size and current revision.</summary>
public sealed class RoutineSummaryResponse
{
    public RoutineSummaryResponse(int id, string name, Guid revision, int dayCount, int exerciseCount, DateOnly? reviewOn = null)
    {
        Id = id;
        Name = name;
        Revision = revision;
        DayCount = dayCount;
        ExerciseCount = exerciseCount;
        ReviewOn = reviewOn;
    }

    public int Id { get; }
    public string Name { get; }
    public Guid Revision { get; }
    public int DayCount { get; }
    public int ExerciseCount { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? ReviewOn { get; }
}
