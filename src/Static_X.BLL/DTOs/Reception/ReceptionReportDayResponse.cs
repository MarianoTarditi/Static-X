namespace BLL.DTOs.Reception;

/// <summary>Contains admitted visits for one stored business date, not distinct attendees.</summary>
public sealed class ReceptionReportDayResponse
{
    public DateOnly BusinessDate { get; }
    public int AdmittedVisits { get; }

    public ReceptionReportDayResponse(DateOnly businessDate, int admittedVisits)
    {
        BusinessDate = businessDate;
        AdmittedVisits = admittedVisits;
    }
}
