namespace BLL.DTOs.Payments;

public sealed class ReminderSimulationItemResponse
{
    public ReminderSimulationItemResponse(int studentId, string studentName, DateOnly businessDate, DateOnly dueOn, string phase, string deliveryStatus,
        string? scheduledTime = null)
    {
        StudentId = studentId;
        StudentName = studentName;
        BusinessDate = businessDate;
        DueOn = dueOn;
        Phase = phase;
        DeliveryStatus = deliveryStatus;
        ScheduledTime = scheduledTime;
    }
    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly BusinessDate { get; }
    public DateOnly DueOn { get; }
    public string Phase { get; }
    public string DeliveryStatus { get; }
    public string? ScheduledTime { get; }
}
