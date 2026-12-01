namespace BLL.DTOs.Gyms;

/// <summary>An immutable subscription accounting or lifecycle fact, without credential data.</summary>
public sealed class GymSubscriptionEntryResponse
{
    public Guid Id { get; }
    public string Kind { get; }
    public long AmountCents { get; }
    public long DebtCents { get; }
    public int? PeriodSequence { get; }
    public DateTimeOffset RecordedAt { get; }
    public DateTimeOffset? PeriodStart { get; }
    public DateTimeOffset? PeriodEnd { get; }
    public DateTimeOffset? ReceivedAt { get; }
    public string ActorId { get; }

    public GymSubscriptionEntryResponse(Guid id, string kind, long amountCents, long debtCents, int? periodSequence,
        DateTimeOffset recordedAt, DateTimeOffset? periodStart, DateTimeOffset? periodEnd, DateTimeOffset? receivedAt, string actorId)
    {
        Id = id;
        Kind = kind;
        AmountCents = amountCents;
        DebtCents = debtCents;
        PeriodSequence = periodSequence;
        RecordedAt = recordedAt;
        PeriodStart = periodStart;
        PeriodEnd = periodEnd;
        ReceivedAt = receivedAt;
        ActorId = actorId;
    }
}
