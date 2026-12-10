using System.Security.Cryptography;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists reception device registration, revocation and authenticated contact.</summary>
public sealed partial class ReceptionRepository
{
    /// <summary>Registers the device under live selected administrator authority.</summary>
    public async Task RegisterDeviceAsync(string actorId, Guid revision, ReceptionDevice device, CancellationToken cancellationToken)
    {
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(device.GymId, AccountRole.GymAdmin, actorId, revision, cancellationToken);
        context.Set<ReceptionDevice>().Add(device);
        await context.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    /// <summary>Reads one device or a bounded page for the selected administrator without credential material.</summary>
    public async Task<IReadOnlyList<ReceptionDevice>> ReadDevicesAsync(int gymId, string actorId, Guid revision, Guid? deviceId,
        int offset, int limit, CancellationToken cancellationToken)
    {
        await AuthorizeHistoryAsync(gymId, actorId, revision, cancellationToken);
        var devices = context.Set<ReceptionDevice>().Where(row => row.GymId == gymId);
        if (deviceId.HasValue) devices = devices.Where(row => row.Id == deviceId.Value);
        return await devices.OrderBy(row => row.Id).Skip(offset).Take(limit).Select(row => new ReceptionDevice
        {
            Id = row.Id, Name = row.Name, LastContactAt = row.LastContactAt, RevokedAt = row.RevokedAt
        }).ToArrayAsync(cancellationToken);
    }

    /// <summary>Revokes a same-gym device idempotently and preserves its last contact.</summary>
    public async Task<bool> RevokeDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockAndAuthorizeAsync(gymId, AccountRole.GymAdmin, actorId, revision, cancellationToken);
        var device = await context.Set<ReceptionDevice>().SingleOrDefaultAsync(row => row.Id == deviceId && row.GymId == gymId, cancellationToken);
        if (device is null) return false;
        if (device.RevokedAt is null)
        {
            device.RevokedAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }
        await tx.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Validates the device credential and advances contact under the same lock used for revocation.</summary>
    public async Task<bool> RecordDeviceContactAsync(Guid deviceId, byte[] credentialHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var devices = context.Set<ReceptionDevice>();
        var candidate = await devices.Where(row => row.Id == deviceId && row.RevokedAt == null)
            .Select(row => new { row.GymId, row.CredentialHash }).SingleOrDefaultAsync(cancellationToken);
        if (candidate is null || !CryptographicOperations.FixedTimeEquals(candidate.CredentialHash, credentialHash)) return false;

        await using var tx = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await TenantAccountLock.AcquireAsync(context, candidate.GymId, cancellationToken) != 1 ||
            !await context.Gimnasios.AnyAsync(gym => gym.Id == candidate.GymId && gym.IsEnabled, cancellationToken)) return false;
        var device = await devices.SingleOrDefaultAsync(row => row.Id == deviceId && row.GymId == candidate.GymId && row.RevokedAt == null, cancellationToken);
        if (device is null || !CryptographicOperations.FixedTimeEquals(device.CredentialHash, credentialHash)) return false;
        if (device.LastContactAt is null || now > device.LastContactAt.Value)
        {
            device.LastContactAt = now;
            await context.SaveChangesAsync(cancellationToken);
        }
        await tx.CommitAsync(cancellationToken);
        return true;
    }
}
