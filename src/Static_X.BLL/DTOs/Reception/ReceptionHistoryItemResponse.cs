namespace BLL.DTOs.Reception;

/// <summary>Exposes a recorded decision, the current ficha name and its explicit payment attribution.</summary>
public sealed class ReceptionHistoryItemResponse
{
    public long Id { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateTimeOffset OccurredAt { get; }
    public string ActorId { get; }
    public bool Admitted { get; }
    public string Reason { get; }

    public long? LinkedPaymentId { get; }

    public ReceptionHistoryItemResponse(long id, int studentId, string studentName, DateTimeOffset occurredAt, string actorId,
        bool admitted, string reason, long? linkedPaymentId)
    {
        Id = id;
        LinkedPaymentId = linkedPaymentId;
        StudentId = studentId;
        StudentName = studentName;
        OccurredAt = occurredAt;
        ActorId = actorId;
        Admitted = admitted;
        Reason = reason;
    }
}
