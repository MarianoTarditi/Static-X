namespace BLL.DTOs.Students;

/// <summary>Compares the opening-cohort retention of two equal-length periods.</summary>
public sealed class StudentRetentionReportResponse
{
    public StudentRetentionReportResponse(DateTimeOffset? recordingStartedAt, StudentRetentionPeriodResponse current,
        StudentRetentionPeriodResponse previous)
    {
        RecordingStartedAt = recordingStartedAt;
        Current = current;
        Previous = previous;
    }

    public DateTimeOffset? RecordingStartedAt { get; }
    public StudentRetentionPeriodResponse Current { get; }
    public StudentRetentionPeriodResponse Previous { get; }
    public decimal? ChangePercentagePoints => Current.RetentionPercent - Previous.RetentionPercent;
}
