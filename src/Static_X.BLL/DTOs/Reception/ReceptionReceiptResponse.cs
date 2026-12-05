namespace BLL.DTOs.Reception;

/// <summary>Returns the persisted decision for one manual reception attempt.</summary>
public sealed class ReceptionReceiptResponse
{
    public ReceptionReceiptResponse(long id, int gymId, int studentId, string actorId, DateTimeOffset occurredAt,
        DateOnly businessDate, bool admitted, string reason)
    {
        Id = id;
        GymId = gymId;
        StudentId = studentId;
        ActorId = actorId;
        OccurredAt = occurredAt;
        BusinessDate = businessDate;
        Admitted = admitted;
        Reason = reason;
    }

    public long Id { get; }
    public int GymId { get; }
    public int StudentId { get; }
    public string ActorId { get; }
    public DateTimeOffset OccurredAt { get; }
    public DateOnly BusinessDate { get; }
    public bool Admitted { get; }
    public string Reason { get; }
}
