namespace BLL.DTOs.Students;

/// <summary>Requests one page of recorded movements within a selected month.</summary>
public sealed class StudentMovementDetailRequest
{
    public StudentMovementDetailRequest() { }

    public string? From { get; set; }
    public string? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
