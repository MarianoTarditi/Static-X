namespace BLL.DTOs.Students;

/// <summary>Defines the inclusive Buenos Aires date range for roster movements.</summary>
public sealed class StudentMovementReportRequest
{
    public StudentMovementReportRequest() { }
    public string? From { get; set; }
    public string? To { get; set; }
}
