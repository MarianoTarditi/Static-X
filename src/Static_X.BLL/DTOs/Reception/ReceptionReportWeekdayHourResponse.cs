namespace BLL.DTOs.Reception;

/// <summary>Reports admissions for a weekday and local hour, with the number of dates in the denominator.</summary>
public sealed class ReceptionReportWeekdayHourResponse
{
    public int IsoWeekday { get; }
    public int Hour { get; }
    public long AdmittedVisits { get; }
    public int DateCount { get; }
    public decimal? AverageAdmittedVisits { get; }

    public ReceptionReportWeekdayHourResponse(int isoWeekday, int hour, long admittedVisits, int dateCount)
    {
        IsoWeekday = isoWeekday;
        Hour = hour;
        AdmittedVisits = admittedVisits;
        DateCount = dateCount;
        AverageAdmittedVisits = dateCount == 0 ? null : (decimal)admittedVisits / dateCount;
    }
}
