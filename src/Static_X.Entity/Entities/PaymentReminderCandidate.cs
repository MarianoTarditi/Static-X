namespace Entity;

public sealed class PaymentReminderCandidate
{
    public PaymentReminderCandidate() { }

    public int StudentId { get; init; }
    public string StudentName { get; init; } = string.Empty;
    public DateOnly DueOn { get; init; }
    public bool HasConsent { get; init; }
    public bool HasVerifiedWhatsApp { get; init; }
    public bool HasRenewed { get; init; }
    public long PaymentId { get; init; }
    public string? ProtectedRecipient { get; init; }
}
