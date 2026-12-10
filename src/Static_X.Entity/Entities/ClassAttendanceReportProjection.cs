namespace Entity;

public sealed class ClassAttendanceReportProjection
{
    public ClassAttendanceReportProjection(string activity, DateTimeOffset startsAt, long presentCount)
    {
        Activity = activity;
        StartsAt = startsAt;
        PresentCount = presentCount;
    }

    public string Activity { get; }
    public DateTimeOffset StartsAt { get; }
    public long PresentCount { get; }
}
