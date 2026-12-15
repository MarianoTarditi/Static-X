namespace Entity;

public sealed class FeeReminderConsent
{
    public FeeReminderConsent() { }

    public int GymId { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public int StudentId { get; set; }
    public Guid MembershipRevision { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? SenderDigest { get; set; }
    public string? ChallengeDigest { get; set; }
    public DateTimeOffset? ChallengeExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? ProtectedRecipient { get; set; }
}
