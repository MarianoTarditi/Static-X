namespace BLL.DTOs.Payments;

public sealed class ReminderSimulationHistoryResponse
{
    public ReminderSimulationHistoryResponse(IReadOnlyList<ReminderSimulationItemResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
    public IReadOnlyList<ReminderSimulationItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
