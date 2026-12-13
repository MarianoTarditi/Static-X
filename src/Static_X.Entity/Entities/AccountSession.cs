namespace Entity;

public sealed class AccountSession
{
    public Guid Id { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public string StampBinding { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}
