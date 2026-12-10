namespace BLL.DTOs.Reception;

/// <summary>Contains admission series and a comparison with the immediately preceding equal-length period.</summary>
public sealed class ReceptionReportResponse
{
    public DateOnly From { get; }
    public DateOnly To { get; }
    public long TotalAdmittedVisits { get; }
    public IReadOnlyList<ReceptionReportDayResponse> Days { get; }
    public DateOnly PreviousFrom { get; }
    public DateOnly PreviousTo { get; }
    public long PreviousTotalAdmittedVisits { get; }
    public long AdmittedVisitsChange { get; }
    public IReadOnlyList<ReceptionReportHourResponse> Hours { get; }
    public IReadOnlyList<ReceptionReportWeekdayHourResponse> WeekdayHours { get; }

    public ReceptionReportResponse(DateOnly from, DateOnly to, long totalAdmittedVisits,
        IReadOnlyList<ReceptionReportDayResponse> days, DateOnly previousFrom, DateOnly previousTo,
        long previousTotalAdmittedVisits, long admittedVisitsChange, IReadOnlyList<ReceptionReportHourResponse> hours,
        IReadOnlyList<ReceptionReportWeekdayHourResponse> weekdayHours)
    {
        From = from;
        To = to;
        TotalAdmittedVisits = totalAdmittedVisits;
        Days = days;
        PreviousFrom = previousFrom;
        PreviousTo = previousTo;
        PreviousTotalAdmittedVisits = previousTotalAdmittedVisits;
        AdmittedVisitsChange = admittedVisitsChange;
        Hours = hours;
        WeekdayHours = weekdayHours;
    }
}
