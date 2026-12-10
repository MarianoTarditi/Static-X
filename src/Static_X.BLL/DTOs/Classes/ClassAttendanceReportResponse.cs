namespace BLL.DTOs.Classes;

/// <summary>Contains attendance counts by activity over the inclusive class-date range.</summary>
public sealed class ClassAttendanceReportResponse
{
    public ClassAttendanceReportResponse(DateOnly from, DateOnly to, IReadOnlyList<ClassActivityAttendanceResponse> activities)
    {
        From = from;
        To = to;
        Activities = activities;
        TotalPresent = activities.Sum(activity => activity.PresentCount);
    }

    public DateOnly From { get; }
    public DateOnly To { get; }
    public long TotalPresent { get; }
    public IReadOnlyList<ClassActivityAttendanceResponse> Activities { get; }
}
