namespace BLL.DTOs.Accounts;

/// <summary>Represents a personal notification about a confirmed event.</summary>
public sealed class NotificationResponse
{
    public NotificationResponse(string id, DateOnly businessDate, DateTimeOffset occurredAt, long differenceCents, DateTimeOffset? readAt,
        string kind = "cashClosingDiscrepancy", long? amountCents = null, string? className = null,
        DateTimeOffset? classStartsAt = null, int? releasedBookings = null)
    {
        Id = id;
        BusinessDate = businessDate;
        OccurredAt = occurredAt;
        DifferenceCents = differenceCents;
        ReadAt = readAt;
        Kind = kind;
        AmountCents = amountCents;
        ClassName = className;
        ClassStartsAt = classStartsAt;
        ReleasedBookings = releasedBookings;
    }

    public string Id { get; }
    public string Kind { get; }
    public long? AmountCents { get; }
    public string? ClassName { get; }
    public DateTimeOffset? ClassStartsAt { get; }
    public int? ReleasedBookings { get; }
    public DateOnly BusinessDate { get; }
    public DateTimeOffset OccurredAt { get; }
    public long DifferenceCents { get; }
    public DateTimeOffset? ReadAt { get; }
}
