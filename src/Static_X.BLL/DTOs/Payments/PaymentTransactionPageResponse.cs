namespace BLL.DTOs.Payments;

/// <summary>Returns the requested page and total count of matching gym transactions.</summary>
public sealed class PaymentTransactionPageResponse
{
    public IReadOnlyList<PaymentTransactionResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }

    public PaymentTransactionPageResponse(IReadOnlyList<PaymentTransactionResponse> items, int page, int pageSize, int totalCount)
    {
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }
}
