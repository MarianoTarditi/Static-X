namespace BLL.DTOs.Reception;

/// <summary>Describes a locally reported entry or departure.</summary>
public sealed class ReceptionOfflineRecordRequest
{
    public ReceptionOfflineRecordRequest() { }

    public int StudentId { get; init; }
    public string Kind { get; init; } = string.Empty;
    public DateTimeOffset CapturedAt { get; init; }
}
