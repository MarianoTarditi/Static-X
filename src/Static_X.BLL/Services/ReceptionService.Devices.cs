using System.Security.Cryptography;
using BLL.DTOs.Reception;
using Entity;

namespace BLL;

/// <summary>Manages tablet credentials and computes contact freshness from the server clock.</summary>
public sealed partial class ReceptionService
{
    private const int DevicePageSize = 50;
    private const int DeviceTokenBytes = 32;
    private static readonly TimeSpan DeviceOnlineWindow = TimeSpan.FromSeconds(90);

    /// <summary>Issues an opaque credential once and persists only its SHA-256 digest.</summary>
    public async Task<ReceptionDeviceRegistrationResponse> RegisterDeviceAsync(int gymId, string actorId, Guid revision,
        RegisterReceptionDeviceRequest request, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, AccountRole.GymAdmin, actorId, revision);
        if (request?.Name is not { Length: <= 80 } name || string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl))
            throw new ArgumentException("Invalid reception device name.", nameof(request));

        var secret = RandomNumberGenerator.GetBytes(DeviceTokenBytes);
        var device = new ReceptionDevice { Id = Guid.NewGuid(), GymId = gymId, Name = name.Trim(), CredentialHash = SHA256.HashData(secret) };
        await repository.RegisterDeviceAsync(actorId, revision, device, cancellationToken);
        return new ReceptionDeviceRegistrationResponse(device.Id, Convert.ToHexString(secret));
    }

    /// <summary>Returns a fixed-size page of devices and their current connection status.</summary>
    public async Task<IReadOnlyList<ReceptionDeviceResponse>> ListDevicesAsync(int gymId, string actorId, Guid revision, int page,
        CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, AccountRole.GymAdmin, actorId, revision);
        var offset = ((long)page - 1) * DevicePageSize;
        if (offset is < 0 or > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(page));
        var devices = await repository.ReadDevicesAsync(gymId, actorId, revision, null, (int)offset, DevicePageSize, cancellationToken);
        var now = time.GetUtcNow();
        return devices.Select(device => ToDeviceResponse(device, now)).ToArray();
    }

    /// <summary>Returns one device's public status for its selected gym administrator.</summary>
    public async Task<ReceptionDeviceResponse?> ReadDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId,
        CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, AccountRole.GymAdmin, actorId, revision);
        var devices = await repository.ReadDevicesAsync(gymId, actorId, revision, deviceId, 0, 1, cancellationToken);
        return devices.Count == 0 ? null : ToDeviceResponse(devices[0], time.GetUtcNow());
    }

    /// <summary>Requests idempotent revocation of a selected gym's device.</summary>
    public Task<bool> RevokeDeviceAsync(int gymId, string actorId, Guid revision, Guid deviceId, CancellationToken cancellationToken)
    {
        ValidateStaff(gymId, AccountRole.GymAdmin, actorId, revision);
        return repository.RevokeDeviceAsync(gymId, actorId, revision, deviceId, time.GetUtcNow().ToUniversalTime(), cancellationToken);
    }

    /// <summary>Validates the device token format and supplies a server-generated contact time.</summary>
    public Task<bool> RecordDeviceContactAsync(Guid deviceId, string token, CancellationToken cancellationToken) =>
        deviceId == Guid.Empty || token.Length != DeviceTokenBytes * 2 || !token.All(Uri.IsHexDigit)
            ? Task.FromResult(false)
            : repository.RecordDeviceContactAsync(deviceId, SHA256.HashData(Convert.FromHexString(token)),
                time.GetUtcNow().ToUniversalTime(), cancellationToken);

    /// <summary>Maps a public device status using a bounded recent contact window.</summary>
    private static ReceptionDeviceResponse ToDeviceResponse(ReceptionDevice device, DateTimeOffset now) =>
        new(device.Id, device.Name, device.LastContactAt, device.RevokedAt,
            device.RevokedAt is null && device.LastContactAt is { } contact && contact <= now && now - contact <= DeviceOnlineWindow);
}
