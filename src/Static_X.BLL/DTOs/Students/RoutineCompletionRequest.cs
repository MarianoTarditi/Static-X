using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.Students;

/// <summary>Sets a completion mark for the displayed business date.</summary>
public sealed class RoutineCompletionRequest
{
    [Required] public DateOnly? BusinessDate { get; init; }
    [Required] public bool? Completed { get; init; }
}
