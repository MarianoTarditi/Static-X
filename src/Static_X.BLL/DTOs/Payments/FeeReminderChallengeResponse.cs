namespace BLL.DTOs.Payments;

public sealed class FeeReminderChallengeResponse
{
    public const string Prefix = "CUOTA ";

    public FeeReminderChallengeResponse(string message, DateTimeOffset expiresAt)
    {
        Message = message;
        ExpiresAt = expiresAt;
    }

    public string Message { get; }
    public DateTimeOffset ExpiresAt { get; }
}
