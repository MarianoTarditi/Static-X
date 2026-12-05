namespace Entity;

/// <summary>Contains the recorded decision and current same-gym ficha name needed by reception history.</summary>
public sealed class ReceptionHistoryProjection
{
    public int StudentId { get; }
    public string StudentName { get; }
    public DateTimeOffset OccurredAt { get; }
    public string ActorId { get; }
    public ReceptionReason Reason { get; }

    public ReceptionHistoryProjection(int studentId, string studentName, DateTimeOffset occurredAt, string actorId, ReceptionReason reason)
    {
        StudentId = studentId;
        StudentName = studentName;
        OccurredAt = occurredAt;
        ActorId = actorId;
        Reason = reason;
    }
}
