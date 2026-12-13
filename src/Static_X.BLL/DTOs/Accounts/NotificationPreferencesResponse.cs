namespace BLL.DTOs.Accounts;

public sealed class NotificationPreferencesResponse
{
    public NotificationPreferencesResponse(bool cashClosingDiscrepancy, bool paymentVoided, bool classCancelled = true)
    {
        CashClosingDiscrepancy = cashClosingDiscrepancy;
        PaymentVoided = paymentVoided;
        ClassCancelled = classCancelled;
    }

    public bool CashClosingDiscrepancy { get; }
    public bool PaymentVoided { get; }
    public bool ClassCancelled { get; }
}
