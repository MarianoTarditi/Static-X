namespace BLL.DTOs.Reception;

/// <summary>Exposes a recorded decision and the current ficha name without its audit identifier.</summary>
public sealed class ReceptionHistoryItemResponse
{
    public int StudentId { get; }
    public string StudentName { get; }
    public DateTimeOffset OccurredAt { get; }
    public string ActorId { get; }
    public bool Admitted { get; }
    public string Reason { get; }

    public ReceptionHistoryItemResponse(int studentId, string studentName, DateTimeOffset occurredAt, string actorId, bool admitted, string reason)
    {
        StudentId = studentId;
        StudentName = studentName;
        OccurredAt = occurredAt;
        ActorId = actorId;
        Admitted = admitted;
        Reason = reason;
    }
}
