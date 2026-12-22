using Entity;

namespace DAL.Repositories.Interfaces;

// The actor identifier comes from the trusted session; every write revalidates its persisted platform authority.
public interface IPlatformUserRepository
{
    Task<PlatformPersonPage> ListAsync(string? normalizedSearch, int offset, int pageSize, CancellationToken ct);
    Task<AccessChangeOutcome> SetEnabledAsync(string actorAccountId, string accountId, bool enabled, CancellationToken ct);
    Task<AccessChangeOutcome> SetPlatformAdministratorAsync(string actorAccountId, string accountId, bool grant, CancellationToken ct);
}
