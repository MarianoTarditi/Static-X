using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Students;

/// <summary>Describes a non-identifying training brief for a suggested routine.</summary>
public sealed class RoutineAiBriefRequest
{
    [Required]
    public string Goal { get; init; } = string.Empty;
    [Required]
    public string Level { get; init; } = string.Empty;
    [Range(1, 7)]
    public int DaysPerWeek { get; init; }
    [Range(15, 180)]
    public int MinutesPerSession { get; init; }
    public string[] Equipment { get; init; } = [];
    public string[] Restrictions { get; init; } = [];
    [MaxLength(1000)]
    public string? AdditionalInstructions { get; init; }
}
