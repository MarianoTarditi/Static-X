namespace BLL.DTOs.Payments;

/// <summary>Returns the current business date and a counted page of recent registrations.</summary>
public sealed class RecentPaymentPageResponse
{
    public DateOnly BusinessDate { get; }
    public IReadOnlyList<RecentPaymentResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }

    public RecentPaymentPageResponse(DateOnly businessDate, IReadOnlyList<RecentPaymentResponse> items, int page,
        int pageSize, int totalCount)
    {
        BusinessDate = businessDate;
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
}
