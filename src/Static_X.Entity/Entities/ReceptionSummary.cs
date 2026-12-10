namespace Entity;

/// <summary>Contains daily counts of persisted reception decisions without personal data.</summary>
public sealed class ReceptionSummary
{
    public int TotalAttempts { get; init; }
    public int AdmittedAttempts { get; init; }
    public int CoverageExpiredDenials { get; init; }
    public int InactiveStudentDenials { get; init; }
    public int NoPaymentDenials { get; init; }
    public int CoverageNotStartedDenials { get; init; }
    public long DoorCollectedCents { get; set; }
    public int CurrentOccupancy { get; set; }

    public ReceptionSummary() { }
}
