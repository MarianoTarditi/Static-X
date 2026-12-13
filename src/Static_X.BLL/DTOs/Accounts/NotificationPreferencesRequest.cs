namespace BLL.DTOs.Accounts;

public sealed class NotificationPreferencesRequest
{
    public NotificationPreferencesRequest() { }

    public bool? CashClosingDiscrepancy { get; set; }
    public bool? PaymentVoided { get; set; }
    public bool? ClassCancelled { get; set; }
}
