using System.ComponentModel.DataAnnotations;
using Entity;

namespace BLL.DTOs.Students;

/// <summary>Optional filters and paging for the selected gym's student roster.</summary>
public sealed class StudentRosterRequest
{
    public StudentRosterRequest() { }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 100)]
    public int PageSize { get; init; } = 20;

    [MaxLength(320)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Search { get; init; }

    public bool? Activo { get; init; }
    public PaymentStatus? PaymentStatus { get; init; }
    public StudentRosterAppAccessState? AppAccessState { get; init; }
    public bool RoutineReviewDue { get; init; }
    /// <summary>Optional segment: true lists registered students, false lists fichas without an accepted account.</summary>
    public bool? Registered { get; init; }
    /// <summary>Optional GymAdmin-only filter: the opaque account identifier of the assigned trainer.</summary>
    [MaxLength(450)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Trainer { get; init; }
    /// <summary>Optional routine presence filter: "any" keeps fichas with routines, "none" keeps fichas without any.</summary>
    [MaxLength(8)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Routine { get; init; }
    public StudentRosterSort Sort { get; init; } = StudentRosterSort.CoverageEnd;
    public bool Descending { get; init; }
}
