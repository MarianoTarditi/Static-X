namespace Entity;

/// <summary>Reports a transport observation without claiming delivery or exposing provider errors.</summary>
public sealed class ClassWaitlistDispatchResult
{
    public ClassWaitlistDispatchOutcome Outcome { get; }
    public string? MessageId { get; }

    public ClassWaitlistDispatchResult(ClassWaitlistDispatchOutcome outcome, string? messageId = null)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if (outcome == ClassWaitlistDispatchOutcome.Accepted &&
            (string.IsNullOrEmpty(messageId) || messageId.Length > 512 || messageId.Any(c => c < '!' || c > '~')))
            throw new ArgumentException("An accepted observation requires a bounded provider identifier.", nameof(messageId));
        if (outcome != ClassWaitlistDispatchOutcome.Accepted && messageId is not null)
            throw new ArgumentException("Only acceptance may carry a provider identifier.", nameof(messageId));
        this.Outcome = outcome;
        this.MessageId = messageId;
    }
}
