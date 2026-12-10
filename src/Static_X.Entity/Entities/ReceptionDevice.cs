namespace Entity;

public sealed class ReceptionDevice
{
    public Guid Id { get; set; }
    public int GymId { get; set; }
    public string Name { get; set; } = string.Empty;
    public byte[] CredentialHash { get; set; } = [];
    public DateTimeOffset? LastContactAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
