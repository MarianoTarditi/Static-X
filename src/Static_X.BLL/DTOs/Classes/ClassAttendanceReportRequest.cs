namespace BLL.DTOs.Classes;

/// <summary>Specifies an inclusive range of Buenos Aires class dates.</summary>
public sealed class ClassAttendanceReportRequest
{
    public ClassAttendanceReportRequest() { }

    public string? From { get; set; }
    public string? To { get; set; }
}
