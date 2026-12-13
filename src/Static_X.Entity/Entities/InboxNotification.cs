namespace Entity;

public sealed class InboxNotification
{
    public InboxNotification() { }

    public long Id { get; set; }
    public int GymId { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public DateOnly? BusinessDate { get; set; }
    public CashClosing? CashClosing { get; set; }
    public int? StudentId { get; set; }
    public long? PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public Guid? ClassId { get; set; }
    public GymClassSession? ClassSession { get; set; }
    public DateTimeOffset? ClassCancelledAt { get; set; }
    public int? ReleasedBookings { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
}
