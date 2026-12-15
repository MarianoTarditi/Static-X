namespace BLL.DTOs.Payments;

public sealed class RecordReminderSimulationRequest
{
    public RecordReminderSimulationRequest() { }
    public string Phase { get; init; } = string.Empty;
    public DateOnly BusinessDate { get; init; }
}
