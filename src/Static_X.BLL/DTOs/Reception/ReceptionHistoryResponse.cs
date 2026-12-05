namespace BLL.DTOs.Reception;

/// <summary>Contains the selected gym's current-day history and pagination metadata.</summary>
public sealed class ReceptionHistoryResponse
{
    public DateOnly BusinessDate { get; }
    public IReadOnlyList<ReceptionHistoryItemResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }

    public ReceptionHistoryResponse(DateOnly businessDate, IReadOnlyList<ReceptionHistoryItemResponse> items, int page, int pageSize, int totalCount)
    {
        BusinessDate = businessDate;
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
}
