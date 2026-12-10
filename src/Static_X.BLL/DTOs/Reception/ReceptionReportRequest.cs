namespace BLL.DTOs.Reception;

/// <summary>Supplies the inclusive business-date range for a reception report.</summary>
public sealed class ReceptionReportRequest
{
    public string? From { get; set; }
    public string? To { get; set; }

    public ReceptionReportRequest()
    {
    }
}
