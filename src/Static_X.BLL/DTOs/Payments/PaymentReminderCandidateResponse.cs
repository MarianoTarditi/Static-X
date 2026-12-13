namespace BLL.DTOs.Payments;

public sealed class PaymentReminderCandidateResponse
{
    public PaymentReminderCandidateResponse(int studentId, string studentName, DateOnly dueOn, string deliveryStatus)
    {
        StudentId = studentId;
        StudentName = studentName;
        DueOn = dueOn;
        DeliveryStatus = deliveryStatus;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly DueOn { get; }
    public string DeliveryStatus { get; }
}
