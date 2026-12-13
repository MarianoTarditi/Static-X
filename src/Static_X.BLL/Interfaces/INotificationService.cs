using BLL.DTOs.Accounts;

namespace BLL.Services.Interfaces;

public interface INotificationService
{
    Task<NotificationPreferencesResponse> ReadPreferencesAsync(int gymId, string actor, Guid revision, CancellationToken cancellationToken);
    Task SavePreferencesAsync(int gymId, string actor, Guid revision, NotificationPreferencesRequest request, CancellationToken cancellationToken);
    Task<NotificationPageResponse> ReadAsync(int gymId, string actor, Guid revision, NotificationListRequest request, CancellationToken cancellationToken);
    Task<bool> MarkReadAsync(int gymId, string actor, Guid revision, long? id, CancellationToken cancellationToken);
}
