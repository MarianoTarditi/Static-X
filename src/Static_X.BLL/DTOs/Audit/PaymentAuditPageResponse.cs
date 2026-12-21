namespace BLL.DTOs.Audit;

/// <summary>A page of the fee collection audit report with the period actually applied.</summary>
public sealed class PaymentAuditPageResponse
{
    public PaymentAuditPageResponse(IReadOnlyList<PaymentAuditItemResponse> items, DateOnly from, DateOnly to, int page, int pageSize, int totalCount)
    {
        Items = items;
        From = from;
        To = to;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public IReadOnlyList<PaymentAuditItemResponse> Items { get; }
    public DateOnly From { get; }
    public DateOnly To { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
