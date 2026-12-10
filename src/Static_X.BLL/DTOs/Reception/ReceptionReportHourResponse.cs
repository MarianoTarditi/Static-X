namespace BLL.DTOs.Reception;

/// <summary>Contains admitted visits in one Buenos Aires hour across the requested period.</summary>
public sealed class ReceptionReportHourResponse
{
    public int Hour { get; }
    public long AdmittedVisits { get; }

    public ReceptionReportHourResponse(int hour, long admittedVisits)
    {
        Hour = hour;
        AdmittedVisits = admittedVisits;
    }
}
