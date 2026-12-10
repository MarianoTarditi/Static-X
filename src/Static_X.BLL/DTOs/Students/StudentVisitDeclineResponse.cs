using Entity;

namespace BLL.DTOs.Students;

/// <summary>Describes an observed reduction in admitted visits and current fee context.</summary>
public sealed class StudentVisitDeclineResponse
{
    public StudentVisitDeclineResponse(int studentId, string studentName, DateOnly? lastVisitDate, IReadOnlyList<long> weeklyVisits,
        PaymentStatus paymentStatus, DateOnly? coverageEndExclusive, string riskLevel, string reason)
    {
        StudentId = studentId;
        StudentName = studentName;
        LastVisitDate = lastVisitDate;
        WeeklyVisits = weeklyVisits;
        PaymentStatus = paymentStatus;
        CoverageEndExclusive = coverageEndExclusive;
        RiskLevel = riskLevel;
        Reason = reason;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public DateOnly? LastVisitDate { get; }
    public IReadOnlyList<long> WeeklyVisits { get; }
    public PaymentStatus PaymentStatus { get; }
    public DateOnly? CoverageEndExclusive { get; }
    public string RiskLevel { get; }
    public string Reason { get; }
}
