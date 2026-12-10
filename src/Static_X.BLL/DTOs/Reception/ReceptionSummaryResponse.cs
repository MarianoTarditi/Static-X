namespace BLL.DTOs.Reception;

/// <summary>Contains daily reception decision counts and explicitly linked payment totals in ARS cents.</summary>
public sealed class ReceptionSummaryResponse
{
    public DateOnly BusinessDate { get; }
    public int TotalAttempts { get; }
    public int AdmittedAttempts { get; }
    public int CoverageExpiredDenials { get; }
    public int InactiveStudentDenials { get; }
    public int NoPaymentDenials { get; }
    public int CoverageNotStartedDenials { get; }
    public long DoorCollectedCents { get; }
    public int CurrentOccupancy { get; }

    public ReceptionSummaryResponse(DateOnly businessDate, int totalAttempts, int admittedAttempts,
        int coverageExpiredDenials, int inactiveStudentDenials, int noPaymentDenials, int coverageNotStartedDenials, long doorCollectedCents,
        int currentOccupancy)
    {
        BusinessDate = businessDate;
        TotalAttempts = totalAttempts;
        AdmittedAttempts = admittedAttempts;
        CoverageExpiredDenials = coverageExpiredDenials;
        InactiveStudentDenials = inactiveStudentDenials;
        NoPaymentDenials = noPaymentDenials;
        CoverageNotStartedDenials = coverageNotStartedDenials;
        DoorCollectedCents = doorCollectedCents;
        CurrentOccupancy = currentOccupancy;
    }
}
