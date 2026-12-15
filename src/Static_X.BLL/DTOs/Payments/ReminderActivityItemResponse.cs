namespace BLL.DTOs.Payments;

/// <summary>Describes a local reminder attempt without destination or verification details.</summary>
public sealed class ReminderActivityItemResponse
{
    public ReminderActivityItemResponse(int studentId, string studentName, DateOnly businessDate, string phase, string status, string? omissionReason)
    {
        StudentId = studentId;
        StudentName = studentName;
        BusinessDate = businessDate;
        Phase = phase;
        Status = status;
        OmissionReason = omissionReason;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly BusinessDate { get; }
    public string Phase { get; }
    public string Status { get; }
    public string? OmissionReason { get; }
}
