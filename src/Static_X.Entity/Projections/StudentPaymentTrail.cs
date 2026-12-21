namespace Entity;

/// <summary>Everything needed to rebuild how a student's fee coverage reached its current state.</summary>
public sealed class StudentPaymentTrail
{
    public StudentPaymentTrail(int studentId, string studentName, bool isDeleted, IReadOnlyList<PaymentAuditEntry> entries,
        DateOnly? currentPaidUntil, int validPayments)
    {
        StudentId = studentId;
        StudentName = studentName;
        IsDeleted = isDeleted;
        Entries = entries;
        CurrentPaidUntil = currentPaidUntil;
        ValidPayments = validPayments;
    }

    public int StudentId { get; }
    public string StudentName { get; }
    public bool IsDeleted { get; }
    // Every audit record of the student, oldest first.
    public IReadOnlyList<PaymentAuditEntry> Entries { get; }
    // Exclusive coverage end of the latest valid payment today; null when the student has none.
    public DateOnly? CurrentPaidUntil { get; }
    public int ValidPayments { get; }
}
