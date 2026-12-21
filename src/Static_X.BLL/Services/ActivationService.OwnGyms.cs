using System.Security.Cryptography;
using System.Text;
using BLL.DTOs.Activations;

namespace BLL;

/// <summary>Validates gym creation requested by an existing gym administrator for itself.</summary>
public sealed partial class ActivationService
{
    /// <summary>Validates the name and key, scopes the idempotency key to the person and asks persistence to create a disabled owned gym.</summary>
    public async Task<int?> CreateOwnGymAsync(string accountId, string securityStamp, CreateOwnGymRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450 || string.IsNullOrWhiteSpace(securityStamp))
            throw new UnauthorizedAccessException();
        var gymName = request.GymName?.Trim();
        if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > 128 || string.IsNullOrWhiteSpace(gymName) || gymName.Length > 200)
            throw new ArgumentException("Invalid own gym input.");
        try
        {
            return await repository.CreateOwnGymAsync(accountId, securityStamp, OwnGymKey(accountId, request.Key), gymName, ct);
        }
        catch (DAL.Repositories.Exceptions.PlatformAccountMembershipException) { throw new BLL.Exceptions.PlatformTenantAccessException(); }
        catch (DAL.Repositories.Exceptions.ProvisioningConflictException) { throw new BLL.Exceptions.ProvisioningConflictException(); }
        catch (DAL.Repositories.Exceptions.PendingGymLimitException) { throw new BLL.Exceptions.PendingGymLimitException(); }
    }

    /// <summary>Derives a person-scoped provisioning key so self-created gyms never collide with platform provisioning keys.</summary>
    private static string OwnGymKey(string accountId, string key) =>
        "own:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(accountId + "\n" + key)));
}
