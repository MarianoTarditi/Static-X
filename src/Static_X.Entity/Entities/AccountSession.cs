namespace Entity;

public sealed class AccountSession
{
    public Guid Id { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public string StampBinding { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    // Coarse browser and OS label parsed from the User-Agent at sign-in, e.g. "Chrome · Windows"; null when unknown.
    public string? DeviceLabel { get; set; }
}
