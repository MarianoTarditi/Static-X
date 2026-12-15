namespace BLL.DTOs.Payments;

public sealed class FeeReminderScheduleSettings
{
    public FeeReminderScheduleSettings() { }

    public bool? BeforeEnabled { get; init; }
    public string? BeforeTime { get; init; }
    public bool? DueEnabled { get; init; }
    public string? DueTime { get; init; }
    public bool? OverdueEnabled { get; init; }
    public string? OverdueTime { get; init; }
}
