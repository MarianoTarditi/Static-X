namespace BLL.DTOs.Payments;

/// <summary>Returns a page of matching local reminder attempts.</summary>
public sealed class ReminderActivityResponse
{
    public ReminderActivityResponse(IReadOnlyList<ReminderActivityItemResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<ReminderActivityItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
