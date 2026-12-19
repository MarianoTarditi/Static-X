using Entity;

namespace DAL.Repositories.Interfaces;

public interface INotificationRepository
{
    Task<(long UnreadCount, InboxNotification[] Items)> ReadAsync(int gymId, string actor, Guid revision,
        bool unreadOnly, long? beforeId, int take, CancellationToken cancellationToken);

    Task<bool> MarkReadAsync(int gymId, string actor, Guid revision, long? id, DateTimeOffset readAt, CancellationToken cancellationToken);
}
