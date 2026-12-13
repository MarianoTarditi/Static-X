namespace BLL.DTOs.Payments;

public sealed class PaymentReminderPreviewResponse
{
    public PaymentReminderPreviewResponse(DateOnly businessDate, IReadOnlyList<PaymentReminderCandidateResponse> items,
        int page, int pageSize, int totalCount)
    {
        BusinessDate = businessDate;
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
    }

    public DateOnly BusinessDate { get; }
    public IReadOnlyList<PaymentReminderCandidateResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
}
