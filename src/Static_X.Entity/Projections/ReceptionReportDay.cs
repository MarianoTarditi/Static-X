namespace Entity;

/// <summary>Projects the persisted admitted-visit count for a business date without personal data.</summary>
public sealed class ReceptionReportDay
{
    public DateOnly BusinessDate { get; }
    public int AdmittedVisits { get; }

    public ReceptionReportDay(DateOnly businessDate, int admittedVisits)
    {
        BusinessDate = businessDate;
        AdmittedVisits = admittedVisits;
    }
}
