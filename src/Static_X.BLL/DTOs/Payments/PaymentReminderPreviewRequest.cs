namespace BLL.DTOs.Payments;

public sealed class PaymentReminderPreviewRequest
{
    public PaymentReminderPreviewRequest() { }

    public string Phase { get; init; } = "before";
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
