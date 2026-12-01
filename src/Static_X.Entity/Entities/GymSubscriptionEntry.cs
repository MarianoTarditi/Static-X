namespace Entity;

public sealed class GymSubscriptionEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int GymId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public int? PeriodSequence { get; set; }
    public DateTime? PeriodStartUtc { get; set; }
    public DateTime? PeriodEndUtc { get; set; }
    public long AmountCents { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public DateTime? ReceivedAtUtc { get; set; }
    public string ActorId { get; set; } = string.Empty;
    public Guid? RequestKey { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public long ResultDebtCents { get; set; }
}
