namespace BLL.DTOs.Payments;

/// <summary>Contains a page of original closing snapshots.</summary>
public sealed class CashClosingPageResponse
{
    public CashClosingPageResponse(IReadOnlyList<CashClosingResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<CashClosingResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
