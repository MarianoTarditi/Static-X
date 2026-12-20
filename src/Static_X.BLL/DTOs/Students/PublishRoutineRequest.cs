using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Students;

/// <summary>Creates a named routine or replaces one using the revision observed when editing began.</summary>
public sealed class PublishRoutineRequest
{
    internal const int NameMaxLength = 100;
    internal const int InstructionsMaxLength = 2000;

    public PublishRoutineRequest() { }

    /// <summary>Required when replacing an existing routine; ignored when creating one.</summary>
    public Guid? ExpectedRevision { get; init; }

    [Required, MaxLength(NameMaxLength)]
    public string? Name { get; init; }

    [MaxLength(InstructionsMaxLength)]
    public string? Instructions { get; init; }
    public DateOnly? ReviewOn { get; init; }

    [Required, MinLength(1), MaxLength(31)]
    public RoutineDayRequest?[] Days { get; init; } = [];
}
