namespace Entity;

/// <summary>Projects an admitted-visit count for a business hour without personal data.</summary>
public sealed class ReceptionReportHour
{
    public int Hour { get; }
    public long AdmittedVisits { get; }

    public ReceptionReportHour(DayOfWeek dayOfWeek, int hour, long admittedVisits)
    {
        DayOfWeek = dayOfWeek;
        Hour = hour;
        AdmittedVisits = admittedVisits;
    }

    public DayOfWeek DayOfWeek { get; }
}
