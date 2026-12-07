namespace BLL.DTOs.Classes;

/// <summary>Returns the one-time code only to its authenticated owner immediately after issuance.</summary>
public sealed class WaitlistWhatsAppChallengeResponse
{
    public WaitlistWhatsAppChallengeResponse(string challenge, DateTimeOffset expiresAt) { Challenge = challenge; ExpiresAt = expiresAt; }
    public string Challenge { get; }
    public DateTimeOffset ExpiresAt { get; }
}
