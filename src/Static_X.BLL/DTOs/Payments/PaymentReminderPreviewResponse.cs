namespace BLL.DTOs.Payments;

public sealed class PaymentReminderPreviewResponse
{
    public PaymentReminderPreviewResponse(DateOnly businessDate, IReadOnlyList<PaymentReminderCandidateResponse> items,
        int page, int pageSize, int totalCount, string? scheduledTime = null)
    {
        BusinessDate = businessDate;
        Items = items;
        Page = page;
        PageSize = pageSize;
        TotalCount = totalCount;
        ScheduledTime = scheduledTime;
    }

    public DateOnly BusinessDate { get; }
    public IReadOnlyList<PaymentReminderCandidateResponse> Items { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalCount { get; }
    public string? ScheduledTime { get; }
}
