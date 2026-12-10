namespace BLL.DTOs.Classes;

/// <summary>Counts present marks for one activity in the selected period.</summary>
public sealed class ClassActivityAttendanceResponse
{
    public ClassActivityAttendanceResponse(string activity, long presentCount)
    {
        Activity = activity;
        PresentCount = presentCount;
    }

    public string Activity { get; }
    public long PresentCount { get; }
}
