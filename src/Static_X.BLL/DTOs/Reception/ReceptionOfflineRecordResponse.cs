namespace BLL.DTOs.Reception;

/// <summary>Shows an offline report and the outcome of staff review, if any.</summary>
public sealed class ReceptionOfflineRecordResponse
{
    public long Id { get; }
    public Guid DeviceId { get; }
    public Guid EventId { get; }
    public int StudentId { get; }
    public string Kind { get; }
    public DateTimeOffset CapturedAt { get; }
    public DateTimeOffset ReceivedAt { get; }
    public string? Disposition { get; }
    public DateTimeOffset? ReviewedAt { get; }

    public ReceptionOfflineRecordResponse(long id, Guid deviceId, Guid eventId, int studentId, string kind,
        DateTimeOffset capturedAt, DateTimeOffset receivedAt, string? disposition, DateTimeOffset? reviewedAt)
    {
        Id = id;
        DeviceId = deviceId;
        EventId = eventId;
        StudentId = studentId;
        Kind = kind;
        CapturedAt = capturedAt;
        ReceivedAt = receivedAt;
        Disposition = disposition;
        ReviewedAt = reviewedAt;
    }
}
