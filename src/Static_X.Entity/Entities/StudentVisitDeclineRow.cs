namespace Entity;

/// <summary>Contains the visit counts and fee context for one follow-up candidate.</summary>
public sealed class StudentVisitDeclineRow
{
    public StudentVisitDeclineRow() { }

    public int StudentId { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public DateOnly? LastVisitDate { get; init; }
    public long Week1 { get; init; }
    public long Week2 { get; init; }
    public long Week3 { get; init; }
    public long Week4 { get; init; }
    public DateOnly? CoverageEndExclusive { get; init; }
}
