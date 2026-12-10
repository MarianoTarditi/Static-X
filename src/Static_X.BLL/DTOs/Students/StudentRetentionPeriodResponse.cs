namespace BLL.DTOs.Students;

/// <summary>Contains the opening cohort and its retention at the end of a covered period.</summary>
public sealed class StudentRetentionPeriodResponse
{
    public StudentRetentionPeriodResponse(DateOnly from, DateOnly to, long? openingActive = null, long? retainedActive = null)
    {
        From = from;
        To = to;
        OpeningActive = openingActive;
        RetainedActive = retainedActive;
        RetentionPercent = openingActive > 0 ? retainedActive * 100m / openingActive : null;
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public long? OpeningActive { get; }
    public long? RetainedActive { get; }
    public decimal? RetentionPercent { get; }
}
