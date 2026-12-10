namespace BLL.DTOs.Students;

/// <summary>Contains a page of follow-up candidates and the completed dates evaluated.</summary>
public sealed class StudentVisitDeclinePageResponse
{
    public StudentVisitDeclinePageResponse(DateOnly from, DateOnly to, int page, int pageSize, long totalCount,
        IReadOnlyList<StudentVisitDeclineResponse> items)
    {
        From = from;
        To = to;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
        Items = items;
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public int Page { get; }
    public int PageSize { get; }
    public long TotalCount { get; }
    public IReadOnlyList<StudentVisitDeclineResponse> Items { get; }
}
