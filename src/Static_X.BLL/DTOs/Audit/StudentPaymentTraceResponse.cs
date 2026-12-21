namespace BLL.DTOs.Audit;

/// <summary>The traceability of a student's fee: original state, ordered transformations and current state.</summary>
public sealed class StudentPaymentTraceResponse
{
    public StudentPaymentTraceResponse(int studentId, string studentName, bool isDeleted, DateOnly? originalPaidUntil, bool originalBeforeAudit,
        IReadOnlyList<PaymentAuditItemResponse> transformations, DateOnly? currentPaidUntil, int validPayments)
    {
        StudentId = studentId;
        StudentName = studentName;
        IsDeleted = isDeleted;
        OriginalPaidUntil = originalPaidUntil;
        OriginalBeforeAudit = originalBeforeAudit;
        Transformations = transformations;
        CurrentPaidUntil = currentPaidUntil;
        ValidPayments = validPayments;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public bool IsDeleted { get; }
    public DateOnly? OriginalPaidUntil { get; }
    // True when the original state predates the audit, so it has no author or date.
    public bool OriginalBeforeAudit { get; }
    public IReadOnlyList<PaymentAuditItemResponse> Transformations { get; }
    public DateOnly? CurrentPaidUntil { get; }
    public int ValidPayments { get; }
}
