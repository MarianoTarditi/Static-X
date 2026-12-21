namespace BLL.DTOs.Audit;

/// <summary>A page of the session event log with the period actually applied.</summary>
public sealed class SessionEventPageResponse
{
    public SessionEventPageResponse(IReadOnlyList<SessionEventItemResponse> items, DateOnly from, DateOnly to, int page, int pageSize, int totalCount)
    {
        Items = items;
        From = from;
        To = to;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<SessionEventItemResponse> Items { get; }
    public DateOnly From { get; }
    public DateOnly To { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
