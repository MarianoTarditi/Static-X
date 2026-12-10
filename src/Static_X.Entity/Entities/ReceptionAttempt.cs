namespace Entity;

/// <summary>Records a staff decision for one existing same-gym ficha.</summary>
public sealed class ReceptionAttempt
{
    public long Id { get; private set; }
    public int GymId { get; init; }
    public int StudentId { get; init; }
    public string ActorId { get; init; } = string.Empty;
    public DateTimeOffset OccurredAt { get; init; }
    public DateOnly BusinessDate { get; init; }
    public ReceptionReason Reason { get; init; }
    public Guid? PassId { get; init; }
}
