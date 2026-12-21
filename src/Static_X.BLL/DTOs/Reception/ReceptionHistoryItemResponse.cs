namespace BLL.DTOs.Reception;

/// <summary>Exposes a recorded decision and the current ficha name.</summary>
public sealed class ReceptionHistoryItemResponse
{
    public long Id { get; }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateTimeOffset OccurredAt { get; }
    public string ActorId { get; }
    public bool Admitted { get; }
    public string Reason { get; }

    public ReceptionHistoryItemResponse(long id, int studentId, string studentName, DateTimeOffset occurredAt, string actorId,
        bool admitted, string reason)
    {
        Id = id;
        StudentId = studentId;
        StudentName = studentName;
        OccurredAt = occurredAt;
        ActorId = actorId;
        Admitted = admitted;
        Reason = reason;
    }
}
