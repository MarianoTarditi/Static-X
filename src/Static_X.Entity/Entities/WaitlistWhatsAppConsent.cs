namespace Entity;

/// <summary>Binds an explicit per-gym notice authorization to a verified sender and selected Student membership.</summary>
public sealed class WaitlistWhatsAppConsent
{
    public int GymId { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public int StudentId { get; set; }
    public Guid MembershipRevision { get; set; }
    public string SenderDigest { get; set; } = string.Empty;
    public string? ChallengeDigest { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
}
