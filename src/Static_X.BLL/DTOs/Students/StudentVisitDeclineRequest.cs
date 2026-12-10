namespace BLL.DTOs.Students;

/// <summary>Specifies the page of follow-up candidates to return.</summary>
public sealed class StudentVisitDeclineRequest
{
    public StudentVisitDeclineRequest() { }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
