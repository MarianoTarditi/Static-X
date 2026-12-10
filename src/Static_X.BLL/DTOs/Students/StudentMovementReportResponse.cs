namespace BLL.DTOs.Students;

/// <summary>Contains roster changes and the start of historical recording.</summary>
public sealed class StudentMovementReportResponse
{
    public StudentMovementReportResponse(DateOnly from, DateOnly to, DateTimeOffset? recordingStartedAt,
        IReadOnlyList<StudentMovementMonthResponse> months)
    {
        From = from;
        To = to;
        RecordingStartedAt = recordingStartedAt;
        Months = months;
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public DateTimeOffset? RecordingStartedAt { get; }
    public IReadOnlyList<StudentMovementMonthResponse> Months { get; }
    public long NetActiveChange => Months.Sum(month => month.NetActiveChange);
}
