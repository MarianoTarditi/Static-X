namespace Entity;

public sealed class ClassWaitlistEntry
{
    public ClassWaitlistEntry() { }

    public Guid Id { get; init; }
    public int GymId { get; init; }
    public Guid ClassId { get; init; }
    public int StudentId { get; init; }
    public long Sequence { get; init; }
    public DateTimeOffset EnqueuedAt { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
    public ClassWaitlistClosureReason? ClosureReason { get; set; }
}
