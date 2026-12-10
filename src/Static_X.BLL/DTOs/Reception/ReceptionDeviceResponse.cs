namespace BLL.DTOs.Reception;

/// <summary>Reports the device state and the last contact observed by the server.</summary>
public sealed class ReceptionDeviceResponse
{
    public Guid Id { get; }
    public string Name { get; }
    public DateTimeOffset? LastContactAt { get; }
    public DateTimeOffset? RevokedAt { get; }
    public bool IsOnline { get; }

    public ReceptionDeviceResponse(Guid id, string name, DateTimeOffset? lastContactAt, DateTimeOffset? revokedAt, bool isOnline)
    {
        Id = id;
        Name = name;
        LastContactAt = lastContactAt;
        RevokedAt = revokedAt;
        IsOnline = isOnline;
    }
}
