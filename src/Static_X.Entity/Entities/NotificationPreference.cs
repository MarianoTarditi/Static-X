namespace Entity;

public sealed class NotificationPreference
{
    public NotificationPreference() { }

    public int GymId { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public bool CashClosingDiscrepancy { get; set; } = true;
    public bool PaymentVoided { get; set; } = true;
    public bool ClassCancelled { get; set; } = true;
}
