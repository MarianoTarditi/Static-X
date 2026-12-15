namespace Entity;

public sealed class FeeReminderSimulation
{
    public FeeReminderSimulation() { }

    public long Id { get; set; }
    public int GymId { get; set; }
    public int StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public DateOnly DueOn { get; set; }
    public string Phase { get; set; } = string.Empty;
    public TimeOnly? ScheduledTime { get; set; }
    public string DeliveryStatus { get; set; } = string.Empty;
}
