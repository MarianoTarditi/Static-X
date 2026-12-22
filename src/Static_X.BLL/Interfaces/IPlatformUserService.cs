using BLL.DTOs.AccessControl;

namespace BLL.Services.Interfaces;

public interface IPlatformUserService
{
    Task<PlatformUserListResponse> ListAsync(string actorAccountId, PlatformUserListRequest request, CancellationToken ct = default);
    Task SetEnabledAsync(string actorAccountId, string accountId, bool enabled, CancellationToken ct = default);
    Task SetPlatformAdministratorAsync(string actorAccountId, string accountId, bool grant, CancellationToken ct = default);
}
