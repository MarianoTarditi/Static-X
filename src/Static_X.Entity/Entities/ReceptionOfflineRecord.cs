namespace Entity;

public sealed class ReceptionOfflineRecord
{
    public long Id { get; set; }
    public int GymId { get; set; }
    public Guid DeviceId { get; set; }
    public Guid EventId { get; set; }
    public int StudentId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public DateTimeOffset CapturedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public string ReceivedBy { get; set; } = string.Empty;
    public string? Disposition { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
}
