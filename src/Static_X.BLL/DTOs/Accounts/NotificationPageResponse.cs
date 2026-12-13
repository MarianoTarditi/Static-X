namespace BLL.DTOs.Accounts;

/// <summary>Contains the inbox page, next cursor, and unfiltered unread total.</summary>
public sealed class NotificationPageResponse
{
    public NotificationPageResponse(IReadOnlyList<NotificationResponse> items, long unreadCount, string? nextBeforeId)
    {
        Items = items;
        UnreadCount = unreadCount;
        NextBeforeId = nextBeforeId;
    }

    public IReadOnlyList<NotificationResponse> Items { get; }
    public long UnreadCount { get; }
    public string? NextBeforeId { get; }
}
