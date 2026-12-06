namespace Entity;

public sealed class ClassWaitlistHold
{
    public ClassWaitlistHold() { }

    public Guid Id { get; init; }
    public int GymId { get; init; }
    public Guid ClassId { get; init; }
    public Guid EntryId { get; init; }
    public int StudentId { get; init; }
    public DateTimeOffset IssuedAt { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? ClosedAt { get; set; }
    public ClassWaitlistHoldClosureReason? ClosureReason { get; set; }
}
