namespace BLL.DTOs.Accounts;

/// <summary>Filters the inbox and continues from an optional notification cursor.</summary>
public sealed class NotificationListRequest
{
    public NotificationListRequest() { }

    public bool UnreadOnly { get; set; }
    public long? BeforeId { get; set; }
}
