namespace BLL.DTOs.Students;

/// <summary>Reports the opening-cohort retention of the selected period.</summary>
public sealed class StudentRetentionReportResponse
{
    public StudentRetentionReportResponse(DateTimeOffset? recordingStartedAt, StudentRetentionPeriodResponse current)
    {
        RecordingStartedAt = recordingStartedAt;
        Current = current;
    }

    public DateTimeOffset? RecordingStartedAt { get; }
    public StudentRetentionPeriodResponse Current { get; }
}
